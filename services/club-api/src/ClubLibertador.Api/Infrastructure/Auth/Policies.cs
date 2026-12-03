using System.Diagnostics.Metrics;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Observability;
using Microsoft.AspNetCore.Authorization;

namespace ClubLibertador.Api.Infrastructure.Auth;

/// <summary>Authorization policies; each reads the caller's entitlements resolved from <c>members</c> for this request.</summary>
public static class Policies
{
    /// <summary>A resolved member with a verified email.</summary>
    public const string Member = "Member";

    /// <summary>A resolved member, verified or not (session, verification email).</summary>
    public const string MemberUnverified = "MemberUnverified";

    /// <summary><see cref="Member"/> and entitled (paid or complimentary access), or an admin.</summary>
    public const string Subscriber = "Subscriber";

    /// <summary><see cref="Member"/> and entitled (paid or complimentary access); unlike <see cref="Subscriber"/>, admins need it too (spec 17).</summary>
    public const string Entitled = "Entitled";

    /// <summary><see cref="Member"/>, entitled, with the BUSINESS or PREMIUM plan.</summary>
    public const string Business = "Business";

    /// <summary><see cref="Member"/>, admin, and signed in with MFA.</summary>
    public const string Admin = "Admin";
}

/// <summary>Error codes of authentication and policy failures (401/403).</summary>
public static class AccessCodes
{
    public const string AccountDeleted = "account_deleted";
    public const string EmailNotVerified = "email_not_verified";
    public const string SubscriptionRequired = "subscription_required";
    public const string BusinessPlanRequired = "business_plan_required";
    public const string AdminRequired = "admin_required";
    public const string MfaRequired = "mfa_required";

    internal static string Describe(string code) => code switch
    {
        EmailNotVerified => "Verify your email address to continue.",
        SubscriptionRequired => "An active membership is required.",
        BusinessPlanRequired => "A BUSINESS or PREMIUM plan is required.",
        AdminRequired => "Administrator access is required.",
        MfaRequired => "Sign in again with multi-factor authentication.",
        _ => "The caller is not allowed to perform this action.",
    };
}

public enum AccessLevel
{
    MemberUnverified,
    Member,
    Subscriber,
    Entitled,
    Business,
    Admin,
}

/// <summary>The rules behind <see cref="Policies"/>; <c>null</c> means allowed, otherwise the failure code.</summary>
public static class AccessRules
{
    private static readonly string[] BusinessPlans = ["BUSINESS", "PREMIUM"];

    public static string? Check(AccessLevel level, CallerAccess? access)
    {
        if (access is null)
        {
            return ErrorCodes.Forbidden;
        }

        if (level == AccessLevel.MemberUnverified)
        {
            return null;
        }

        if (!access.EmailVerified)
        {
            return AccessCodes.EmailNotVerified;
        }

        return level switch
        {
            AccessLevel.Subscriber when !access.Entitled && !access.IsAdmin => AccessCodes.SubscriptionRequired,
            AccessLevel.Entitled when !access.Entitled => AccessCodes.SubscriptionRequired,
            AccessLevel.Business when !access.Entitled => AccessCodes.SubscriptionRequired,
            AccessLevel.Business when !BusinessPlans.Contains(access.EffectivePlan) => AccessCodes.BusinessPlanRequired,
            AccessLevel.Admin when !access.IsAdmin => AccessCodes.AdminRequired,
            AccessLevel.Admin when !access.MfaSatisfied => AccessCodes.MfaRequired,
            _ => null,
        };
    }
}

/// <summary>A policy failure with the 403 body's error code (<see cref="AuthorizationFailureReason.Message"/>) and description.</summary>
public sealed class AccessFailureReason(IAuthorizationHandler handler, string code, string? description = null)
    : AuthorizationFailureReason(handler, code)
{
    public string Description { get; } = description ?? AccessCodes.Describe(code);
}

/// <summary>
/// The 401 body of a scheme's challenge: a scheme that knows why the caller isn't authenticated (for example an unpaired counter device)
/// sets its code from <c>HandleChallengeAsync</c>; otherwise the body is <c>unauthorized</c>.
/// </summary>
public static class AuthChallenge
{
    private static readonly object ItemKey = new();

    public static void Set(HttpContext context, string code, string description)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Items[ItemKey] = (code, description);
    }

    internal static (string Code, string Description)? Get(HttpContext context) => context.Items[ItemKey] as (string, string)?;
}

internal sealed record AccessRequirement(AccessLevel Level) : IAuthorizationRequirement;

internal sealed class AccessHandler : AuthorizationHandler<AccessRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AccessRequirement requirement)
    {
        var failure = AccessRules.Check(requirement.Level, CallerAccess.Get(context.Resource as HttpContext));
        if (failure is null)
        {
            context.Succeed(requirement);
        }
        else
        {
            context.Fail(new AccessFailureReason(this, failure));
        }

        return Task.CompletedTask;
    }
}

/// <summary><c>auth_denied_total{code}</c>: 401 and 403 answers by error code.</summary>
public sealed class AuthMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _denied = meter.Meter.CreateCounter<long>(
        "club_api.auth.denied", description: "Requests denied by authentication or authorization, by error code");

    public void Denied(string code) => _denied.Add(1, new KeyValuePair<string, object?>("code", code));
}

internal static class PolicyRegistration
{
    public static AuthorizationBuilder AddClubPolicies(this AuthorizationBuilder builder) => builder
        .AddPolicy(Policies.MemberUnverified, Require(AccessLevel.MemberUnverified))
        .AddPolicy(Policies.Member, Require(AccessLevel.Member))
        .AddPolicy(Policies.Subscriber, Require(AccessLevel.Subscriber))
        .AddPolicy(Policies.Entitled, Require(AccessLevel.Entitled))
        .AddPolicy(Policies.Business, Require(AccessLevel.Business))
        .AddPolicy(Policies.Admin, Require(AccessLevel.Admin));

    private static AuthorizationPolicy Require(AccessLevel level) => new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .AddRequirements(new AccessRequirement(level))
        .Build();
}
