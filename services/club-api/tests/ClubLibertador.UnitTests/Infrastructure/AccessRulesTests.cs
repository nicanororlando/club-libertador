using System.Security.Claims;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class AccessRulesTests
{
    private static readonly CallerAccess Verified = new("m-1", null, Entitled: false, IsAdmin: false, EmailVerified: true, MfaSatisfied: false);

    [Theory]
    [InlineData(AccessLevel.MemberUnverified)]
    [InlineData(AccessLevel.Member)]
    [InlineData(AccessLevel.Subscriber)]
    [InlineData(AccessLevel.Business)]
    [InlineData(AccessLevel.Admin)]
    public void Check_NoResolvedMember_IsForbidden(AccessLevel level) =>
        Assert.Equal(ErrorCodes.Forbidden, AccessRules.Check(level, null));

    [Fact]
    public void Check_MemberUnverified_AllowsAnUnverifiedEmail() =>
        Assert.Null(AccessRules.Check(AccessLevel.MemberUnverified, Verified with { EmailVerified = false }));

    [Theory]
    [InlineData(AccessLevel.Member)]
    [InlineData(AccessLevel.Subscriber)]
    [InlineData(AccessLevel.Business)]
    [InlineData(AccessLevel.Admin)]
    public void Check_UnverifiedEmail_FailsWithEmailNotVerified(AccessLevel level) =>
        Assert.Equal(AccessCodes.EmailNotVerified, AccessRules.Check(level, Verified with { EmailVerified = false, Entitled = true, IsAdmin = true }));

    [Fact]
    public void Check_Member_AllowsAVerifiedMember() => Assert.Null(AccessRules.Check(AccessLevel.Member, Verified));

    [Fact]
    public void Check_SubscriberNotEntitled_FailsWithSubscriptionRequired() =>
        Assert.Equal(AccessCodes.SubscriptionRequired, AccessRules.Check(AccessLevel.Subscriber, Verified));

    [Fact]
    public void Check_SubscriberEntitled_IsAllowed() =>
        Assert.Null(AccessRules.Check(AccessLevel.Subscriber, Verified with { Entitled = true, EffectivePlan = "CUSTOMER" }));

    [Fact]
    public void Check_SubscriberAdminWithoutPlan_IsAllowed() =>
        Assert.Null(AccessRules.Check(AccessLevel.Subscriber, Verified with { IsAdmin = true }));

    [Fact]
    public void Check_EntitledAdminWithoutPlan_FailsWithSubscriptionRequired() =>
        Assert.Equal(AccessCodes.SubscriptionRequired, AccessRules.Check(AccessLevel.Entitled, Verified with { IsAdmin = true, MfaSatisfied = true }));

    [Fact]
    public void Check_EntitledMember_IsAllowed_AndUnverifiedIsNot()
    {
        var entitled = Verified with { Entitled = true, EffectivePlan = "CUSTOMER" };

        Assert.Null(AccessRules.Check(AccessLevel.Entitled, entitled));
        Assert.Equal(AccessCodes.EmailNotVerified, AccessRules.Check(AccessLevel.Entitled, entitled with { EmailVerified = false }));
    }

    [Fact]
    public void Check_BusinessNotEntitled_FailsWithSubscriptionRequired() =>
        Assert.Equal(AccessCodes.SubscriptionRequired, AccessRules.Check(AccessLevel.Business, Verified with { EffectivePlan = "BUSINESS" }));

    [Fact]
    public void Check_BusinessWithCustomerPlan_FailsWithBusinessPlanRequired() =>
        Assert.Equal(
            AccessCodes.BusinessPlanRequired,
            AccessRules.Check(AccessLevel.Business, Verified with { Entitled = true, EffectivePlan = "CUSTOMER" }));

    [Theory]
    [InlineData("BUSINESS")]
    [InlineData("PREMIUM")]
    public void Check_BusinessWithBusinessOrPremium_IsAllowed(string plan) =>
        Assert.Null(AccessRules.Check(AccessLevel.Business, Verified with { Entitled = true, EffectivePlan = plan }));

    [Fact]
    public void Check_AdminWithoutRole_FailsWithAdminRequired() =>
        Assert.Equal(AccessCodes.AdminRequired, AccessRules.Check(AccessLevel.Admin, Verified with { MfaSatisfied = true }));

    [Fact]
    public void Check_AdminWithoutMfa_FailsWithMfaRequired() =>
        Assert.Equal(AccessCodes.MfaRequired, AccessRules.Check(AccessLevel.Admin, Verified with { IsAdmin = true }));

    [Fact]
    public void Check_AdminWithMfa_IsAllowed() =>
        Assert.Null(AccessRules.Check(AccessLevel.Admin, Verified with { IsAdmin = true, MfaSatisfied = true }));

    [Fact]
    public void FailureCode_UsesTheAccessFailureReason()
    {
        var failure = AuthorizationFailure.Failed([
            new AuthorizationFailureReason(new AccessHandler(), "not-a-code"),
            new AccessFailureReason(new AccessHandler(), AccessCodes.MfaRequired),
        ]);

        Assert.Equal(AccessCodes.MfaRequired, EnvelopeAuthorizationResultHandler.FailureCode(failure));
    }

    [Fact]
    public void AccessFailureReason_DescribesKnownCodes_AndKeepsAGivenDescription()
    {
        Assert.Equal("Sign in again with multi-factor authentication.", new AccessFailureReason(new AccessHandler(), AccessCodes.MfaRequired).Description);
        Assert.Equal("Custom.", new AccessFailureReason(new AccessHandler(), "custom_code", "Custom.").Description);
    }

    [Fact]
    public void FailureCode_WithoutAccessReason_IsForbidden()
    {
        Assert.Equal(ErrorCodes.Forbidden, EnvelopeAuthorizationResultHandler.FailureCode(null));
        Assert.Equal(ErrorCodes.Forbidden, EnvelopeAuthorizationResultHandler.FailureCode(AuthorizationFailure.ExplicitFail()));
    }

    [Theory]
    [InlineData(AccessCodes.EmailNotVerified)]
    [InlineData(AccessCodes.SubscriptionRequired)]
    [InlineData(AccessCodes.BusinessPlanRequired)]
    [InlineData(AccessCodes.AdminRequired)]
    [InlineData(AccessCodes.MfaRequired)]
    [InlineData(ErrorCodes.Forbidden)]
    public void Describe_EveryCodeHasADescription(string code) =>
        Assert.False(string.IsNullOrWhiteSpace(AccessCodes.Describe(code)));

    [Fact]
    public void CallerIdentity_ReadsTheActionClaims()
    {
        var user = Principal(
            new Claim("sub", "auth0|1"),
            new Claim(ClubClaims.Email, " ana@example.test "),
            new Claim(ClubClaims.EmailVerified, "True"),
            new Claim(ClubClaims.Name, "Ana"),
            new Claim(ClubClaims.Mfa, "true"));

        Assert.Equal(new CallerIdentity("auth0|1", "ana@example.test", true, "Ana", true), CallerIdentity.From(user));
    }

    [Fact]
    public void CallerIdentity_MissingClaims_AreNullAndMfaFalse()
    {
        var identity = CallerIdentity.From(Principal(new Claim("sub", "auth0|1"), new Claim(ClubClaims.EmailVerified, "maybe")));

        Assert.Equal(new CallerIdentity("auth0|1", null, null, null, false), identity);
    }

    [Fact]
    public void CallerIdentity_WithoutSubject_IsNull() => Assert.Null(CallerIdentity.From(Principal()));

    [Fact]
    public void CurrentUser_ExposesTheResolvedAccess()
    {
        var context = new DefaultHttpContext { User = Principal(new Claim("sub", "auth0|1")) };
        var access = new CallerAccess("m-1", "PREMIUM", Entitled: true, IsAdmin: true, EmailVerified: true, MfaSatisfied: true);
        CallerAccess.Set(context, access);

        var user = new HttpCurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.Equal("m-1", user.MemberId);
        Assert.Equal("PREMIUM", user.EffectivePlan);
        Assert.True(user.Entitled && user.IsAdmin && user.EmailVerified && user.MfaSatisfied);
    }

    [Fact]
    public void CurrentUser_WithoutResolvedAccess_HasNoMember()
    {
        var context = new DefaultHttpContext { User = Principal(new Claim("sub", "auth0|1")) };

        var user = new HttpCurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.Null(user.MemberId);
        Assert.Null(user.EffectivePlan);
        Assert.False(user.Entitled || user.IsAdmin || user.EmailVerified || user.MfaSatisfied);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "Bearer"));
}
