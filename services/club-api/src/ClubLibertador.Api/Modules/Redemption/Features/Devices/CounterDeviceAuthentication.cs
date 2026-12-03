using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Modules.Catalog.Public;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Redemption.Features.Devices;

/// <summary>The counter-device scheme, policy and cookie (spec 18).</summary>
internal static class CounterDeviceAuth
{
    public const string Scheme = "CounterDevice";
    public const string Policy = "CounterDevice";
    public const string CookieName = "__Host-cl_device";
    public const string NotPaired = "device_not_paired";
    public const string BusinessNotVisible = "business_not_visible";

    /// <summary>A year: the shop's phone stays paired until the owner (or a suspension) revokes it.</summary>
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(365);

    /// <summary><c>lastSeenAt</c> is written at most once per hour per device.</summary>
    public static readonly TimeSpan LastSeenResolution = TimeSpan.FromHours(1);

    /// <summary>Host-only (<c>__Host-</c>), HttpOnly, Secure, <c>SameSite=Strict</c>, <c>Path=/</c>.</summary>
    public static CookieOptions CookieOptions(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        MaxAge = maxAge,
    };
}

/// <summary>The paired device of this request, set by <see cref="CounterDeviceAuthenticationHandler"/>; bound as an endpoint parameter.</summary>
internal sealed class CounterDevice(string deviceId, string businessId, string name)
{
    private static readonly object ItemKey = new();

    public string DeviceId { get; } = deviceId;

    public string BusinessId { get; } = businessId;

    public string Name { get; } = name;

    /// <summary>The business's name, set once the policy found it visible.</summary>
    public string BusinessName { get; set; } = string.Empty;

    public static CounterDevice? Get(HttpContext? context) => context?.Items[ItemKey] as CounterDevice;

    public static ValueTask<CounterDevice?> BindAsync(HttpContext context, ParameterInfo parameter) => ValueTask.FromResult(Get(context));

    internal void Attach(HttpContext context) => context.Items[ItemKey] = this;
}

/// <summary>
/// Authenticates a counter device by its <c>__Host-cl_device</c> cookie: the SHA-256 of the value must be an unrevoked device's
/// <c>tokenHash</c>. A challenge (no, unknown or revoked cookie) answers 401 <c>device_not_paired</c> and clears the cookie.
/// </summary>
internal sealed class CounterDeviceAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ICounterDevicesRepository devices,
    TimeProvider timeProvider)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Cookies[CounterDeviceAuth.CookieName];
        if (string.IsNullOrEmpty(token) || token.Length > DeviceSecrets.MaxTokenLength)
        {
            return AuthenticateResult.NoResult();
        }

        var device = await devices.FindActiveByTokenHashAsync(DeviceSecrets.Hash(token), Context.RequestAborted);
        if (device is null)
        {
            return AuthenticateResult.Fail("The device cookie doesn't belong to a paired device.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (device.LastSeenAt <= now - CounterDeviceAuth.LastSeenResolution)
        {
            await devices.TouchAsync(device.PublicId, now, now - CounterDeviceAuth.LastSeenResolution, Context.RequestAborted);
        }

        new CounterDevice(device.PublicId, device.BusinessId, device.Name).Attach(Context);
        var identity = new ClaimsIdentity([new Claim(AuthRegistration.SubjectClaim, $"device:{device.PublicId}")], Scheme.Name, AuthRegistration.SubjectClaim, null);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Request.Cookies.ContainsKey(CounterDeviceAuth.CookieName))
        {
            Response.Cookies.Delete(CounterDeviceAuth.CookieName, CounterDeviceAuth.CookieOptions(maxAge: null));
        }

        AuthChallenge.Set(Context, CounterDeviceAuth.NotPaired, "This phone isn't paired with a business.");
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }
}

internal sealed class CounterDeviceRequirement : IAuthorizationRequirement;

/// <summary>The device's business must be visible now (active, owner's business plan running); otherwise 403 <c>business_not_visible</c>.</summary>
internal sealed class CounterDeviceAuthorizationHandler(IBusinessDirectory directory) : AuthorizationHandler<CounterDeviceRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, CounterDeviceRequirement requirement)
    {
        var httpContext = context.Resource as HttpContext;
        if (CounterDevice.Get(httpContext) is not { } device)
        {
            return;
        }

        var business = await directory.GetVisibleAsync(device.BusinessId, httpContext!.RequestAborted);
        if (business is null)
        {
            context.Fail(new AccessFailureReason(this, CounterDeviceAuth.BusinessNotVisible, "The device's business isn't active."));
            return;
        }

        device.BusinessName = business.Name;
        context.Succeed(requirement);
    }
}
