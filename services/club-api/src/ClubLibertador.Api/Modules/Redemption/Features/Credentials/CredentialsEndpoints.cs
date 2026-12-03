using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Redemption.Features.Credentials;

/// <summary><c>POST /api/v1/users/me/credential</c>: the caller's own live credential (spec 17).</summary>
internal static class CredentialsEndpoints
{
    public const string Path = "/api/v1/users/me/credential";

    public static IEndpointRouteBuilder MapCredentialsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, IssueAsync)
            .WithTags("Credential")
            .WithName("issueMyCredential")
            .WithSummary("Issues the caller's live credential: a signed single-use QR link and two words, valid 45 s, renewed every 25 s")
            .RequireAuthorization(Policies.Entitled)
            .RequireRateLimit(RateLimitPolicies.Credentials)
            .ProducesErrors(
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status429TooManyRequests,
                StatusCodes.Status503ServiceUnavailable);
        return app;
    }

    private static async Task<Created<ApiResponse<CredentialResponse>>> IssueAsync(
        ICurrentUser user, CredentialsService service, CancellationToken cancellationToken) =>
        TypedResults.Created((string?)null, ApiResponse.Of(await service.IssueAsync(user.MemberId!, cancellationToken)));
}
