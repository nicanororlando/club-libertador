using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

public sealed record MeSubscription(
    SubscriptionStatus Status,
    PlanCode Plan,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? PausedUntil,
    DateTimeOffset? PaidThrough,
    DateTimeOffset? AccessUntil);

public sealed record MeComplimentary(PlanCode Plan, DateTimeOffset Until);

/// <summary>The signed-in member: profile, entitlement and membership state.</summary>
public sealed record MeResponse(
    string Id,
    string Email,
    bool EmailVerified,
    string DisplayName,
    bool IsAdmin,
    PlanCode? Plan,
    bool Entitled,
    bool TrialAvailable,
    MeSubscription? Subscription,
    MeComplimentary? Complimentary);

internal static class MembersErrorCodes
{
    public const string MemberNotFound = "member_not_found";
    public const string EmailAlreadyVerified = "email_already_verified";
}

internal sealed partial class MeService(
    IMembersRepository members,
    RequestMember requestMember,
    IAuth0ManagementClient auth0,
    TimeProvider timeProvider,
    ILogger<MeService> logger)
{
    /// <summary>The caller's member as resolved for this request; read again only when resolution didn't keep it.</summary>
    public async Task<MeResponse> GetAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = requestMember.Member is { } resolved && resolved.PublicId == memberId
            ? resolved
            : await members.FindByIdAsync(memberId, cancellationToken)
                ?? throw new NotFoundException(MembersErrorCodes.MemberNotFound, "Member not found.");
        var entitlement = EntitlementRule.Evaluate(member, timeProvider.GetUtcNow());
        return new MeResponse(
            member.PublicId,
            member.Email,
            member.EmailVerified,
            member.DisplayName,
            member.IsAdmin,
            entitlement.EffectivePlan,
            entitlement.Entitled,
            !member.TrialUsed,
            member.Subscription is { } s
                ? new MeSubscription(s.Status, s.Plan, Utc(s.TrialEndsAt), Utc(s.PausedUntil), Utc(s.PaidThrough), Utc(s.AccessUntil))
                : null,
            member.Complimentary is { } c ? new MeComplimentary(c.Plan, Utc(c.Until)) : null);
    }

    public async Task SendVerificationEmailAsync(ICurrentUser user, CancellationToken cancellationToken)
    {
        if (user.EmailVerified)
        {
            throw new ConflictException(MembersErrorCodes.EmailAlreadyVerified, "The email address is already verified.");
        }

        if (!await auth0.SendVerificationEmailAsync(user.AuthSubject!, cancellationToken))
        {
            LogUnknownIdentity(logger, user.MemberId);
            throw new DependencyUnavailableException(Auth0ManagementRegistration.ErrorCode, "The identity provider is unavailable. Try again later.");
        }
    }

    internal static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    internal static DateTimeOffset? Utc(DateTime? value) => value is { } v ? Utc(v) : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth0 has no user for the member; MemberId={MemberId}")]
    private static partial void LogUnknownIdentity(ILogger logger, string? memberId);
}

internal static class MeEndpoints
{
    public static IEndpointRouteBuilder MapMeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users/me")
            .WithTags("Members")
            .RequireAuthorization(Policies.MemberUnverified)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status429TooManyRequests);

        group.MapGet(string.Empty, GetMeAsync)
            .WithName("getMe")
            .WithSummary("Returns the signed-in member, created on the first request, with plan and entitlement");

        group.MapPost("/verification-email", SendVerificationEmailAsync)
            .WithName("sendVerificationEmail")
            .WithSummary("Resends the verification email (one per minute)")
            .RequireRateLimit(RateLimitPolicies.VerificationEmail)
            .Produces<ApiErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ApiErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Ok<ApiResponse<MeResponse>>> GetMeAsync(
        ICurrentUser user, MeService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetAsync(user.MemberId!, cancellationToken)));

    private static async Task<Accepted> SendVerificationEmailAsync(
        ICurrentUser user, MeService service, CancellationToken cancellationToken)
    {
        await service.SendVerificationEmailAsync(user, cancellationToken);
        return TypedResults.Accepted((string?)null);
    }
}
