using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Redemption.Features.Devices;

/// <summary>
/// Counter devices (spec 18): the owner's <c>/api/v1/businesses/me/devices</c> (policy <c>Business</c>, the caller's business only), the
/// anonymous pairing <c>POST /api/v1/devices</c> and the device's own <c>/api/v1/devices/me</c> (policy <c>CounterDevice</c>). Device routes
/// use the cookie, so unsafe methods need the app's <c>Origin</c>.
/// </summary>
internal static class DevicesEndpoints
{
    public const string OwnerPath = "/api/v1/businesses/me/devices";
    public const string DevicesPath = "/api/v1/devices";
    public const string CurrentPath = DevicesPath + "/me";

    public static IEndpointRouteBuilder MapDevicesEndpoints(this IEndpointRouteBuilder app)
    {
        var owner = app.MapGroup(OwnerPath)
            .WithTags("Counter devices")
            .RequireAuthorization(Policies.Business)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        owner.MapPost("/pairing-codes", CreatePairingCodeAsync)
            .WithName("createDevicePairingCode")
            .WithSummary("Creates a one-time code (XXXX-XXXX, 10 minutes) to pair one of the business's counter phones")
            .RequireRateLimit(RateLimitPolicies.DevicePairingCodes)
            .ProducesErrors(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        owner.MapGet(string.Empty, ListAsync)
            .WithName("listMyDevices")
            .WithSummary("Lists the business's paired counter devices (at most 20)")
            .ProducesErrors(StatusCodes.Status404NotFound);

        owner.MapDelete("/{deviceId}", RevokeAsync)
            .WithName("revokeMyDevice")
            .WithSummary("Unpairs one of the business's counter devices; its cookie stops working at once")
            .ProducesErrors(StatusCodes.Status404NotFound);

        app.MapPost(DevicesPath, PairAsync)
            .WithTags("Counter devices")
            .WithName("pairDevice")
            .WithSummary("Pairs this phone with the owner's one-time code and sets the counter-device cookie (__Host-cl_device)")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Sensitive)
            .RequireSameOrigin()
            .Validate<PairDeviceRequest>()
            .ProducesErrors(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status429TooManyRequests,
                StatusCodes.Status503ServiceUnavailable);

        var current = app.MapGroup(CurrentPath)
            .WithTags("Counter devices")
            .RequireAuthorization(CounterDeviceAuth.Policy)
            .RequireSameOrigin()
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        current.MapGet(string.Empty, GetCurrentAsync)
            .WithName("getCurrentDevice")
            .WithSummary("Returns this counter device, its business and the promotion it redeems");

        current.MapDelete(string.Empty, UnpairAsync)
            .WithName("unpairCurrentDevice")
            .WithSummary("Unpairs this counter device and clears its cookie");

        return app;
    }

    private static async Task<Created<ApiResponse<PairingCodeResponse>>> CreatePairingCodeAsync(
        ICurrentUser user, DevicesService service, CancellationToken cancellationToken) =>
        TypedResults.Created((string?)null, ApiResponse.Of(await service.CreatePairingCodeAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<IReadOnlyList<DeviceResponse>>>> ListAsync(
        ICurrentUser user, DevicesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.List(await service.ListAsync(user.MemberId!, cancellationToken)));

    private static async Task<NoContent> RevokeAsync(string deviceId, ICurrentUser user, DevicesService service, CancellationToken cancellationToken)
    {
        await service.RevokeAsync(user.MemberId!, deviceId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Created<ApiResponse<PairedDeviceResponse>>> PairAsync(
        PairDeviceRequest request, DevicesService service, HttpResponse response, CancellationToken cancellationToken)
    {
        var (device, token) = await service.PairAsync(request, cancellationToken);
        response.Cookies.Append(CounterDeviceAuth.CookieName, token, CounterDeviceAuth.CookieOptions(CounterDeviceAuth.CookieLifetime));
        return TypedResults.Created(CurrentPath, ApiResponse.Of(device));
    }

    private static async Task<Ok<ApiResponse<CurrentDeviceResponse>>> GetCurrentAsync(
        CounterDevice device, DevicesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetCurrentAsync(device, cancellationToken)));

    private static async Task<NoContent> UnpairAsync(
        CounterDevice device, DevicesService service, HttpResponse response, CancellationToken cancellationToken)
    {
        await service.UnpairAsync(device, cancellationToken);
        response.Cookies.Delete(CounterDeviceAuth.CookieName, CounterDeviceAuth.CookieOptions(maxAge: null));
        return TypedResults.NoContent();
    }
}
