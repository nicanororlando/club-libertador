using System.Security.Claims;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ClubLibertador.IntegrationTests.Infrastructure;

/// <summary>The registered policies, through the real authorization service, with their failure codes.</summary>
public sealed class PoliciesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly CallerAccess Customer = new("m-1", "CUSTOMER", Entitled: true, IsAdmin: false, EmailVerified: true, MfaSatisfied: false);

    public static TheoryData<string, CallerAccess, string?> Cases => new()
    {
        { Policies.MemberUnverified, Customer with { EmailVerified = false }, null },
        { Policies.Member, Customer with { EmailVerified = false }, AccessCodes.EmailNotVerified },
        { Policies.Member, Customer, null },
        { Policies.Subscriber, Customer with { Entitled = false, EffectivePlan = null }, AccessCodes.SubscriptionRequired },
        { Policies.Subscriber, Customer, null },
        { Policies.Entitled, Customer, null },
        { Policies.Entitled, Customer with { Entitled = false, EffectivePlan = null, IsAdmin = true, MfaSatisfied = true }, AccessCodes.SubscriptionRequired },
        { Policies.Business, Customer, AccessCodes.BusinessPlanRequired },
        { Policies.Business, Customer with { EffectivePlan = "PREMIUM" }, null },
        { Policies.Admin, Customer with { MfaSatisfied = true }, AccessCodes.AdminRequired },
        { Policies.Admin, Customer with { IsAdmin = true }, AccessCodes.MfaRequired },
        { Policies.Admin, Customer with { IsAdmin = true, MfaSatisfied = true }, null },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Policy_EvaluatesTheResolvedAccess(string policy, CallerAccess access, string? expectedFailure)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "auth0|p")], "Test"));
        var context = new DefaultHttpContext { User = user };
        CallerAccess.Set(context, access);
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();

        var result = await authorization.AuthorizeAsync(user, context, policy);

        Assert.Equal(expectedFailure is null, result.Succeeded);
        if (expectedFailure is not null)
        {
            Assert.Equal(expectedFailure, Assert.Single(result.Failure!.FailureReasons).Message);
        }
    }
}
