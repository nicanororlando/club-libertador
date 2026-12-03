using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

/// <summary>
/// <c>POST /api/v1/redemptions</c> (spec 18): a paired counter device (policy <c>CounterDevice</c>, cookie + <c>Origin</c>) redeems a
/// member's QR token or two words for its business's promotion. An unpaired phone gets 401 <c>device_not_paired</c> before anything is
/// read or recorded (DEC-001).
/// </summary>
internal static class RedemptionsEndpoints
{
    public const string Path = "/api/v1/redemptions";

    public static IEndpointRouteBuilder MapRedemptionsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, RedeemAsync)
            .WithTags("Redemptions")
            .WithName("redeem")
            .WithSummary("Verifies a member's QR token or two words on a paired counter device, consumes the credential once and records the redemption")
            .RequireAuthorization(CounterDeviceAuth.Policy)
            .RequireRateLimit(RateLimitPolicies.Redemptions)
            .RequireSameOrigin()
            .Validate<RedemptionRequest>()
            .ProducesErrors(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status429TooManyRequests,
                StatusCodes.Status503ServiceUnavailable);
        return app;
    }

    private static async Task<Created<ApiResponse<RedemptionResult>>> RedeemAsync(
        RedemptionRequest request, CounterDevice device, RedemptionsService service, CancellationToken cancellationToken) =>
        TypedResults.Created((string?)null, ApiResponse.Of(await service.RedeemAsync(device, request, cancellationToken)));
}
