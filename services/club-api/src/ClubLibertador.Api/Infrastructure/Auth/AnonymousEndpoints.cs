using ClubLibertador.Api.Infrastructure.DevAuth;
using ClubLibertador.Api.Infrastructure.Health;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.RateLimiting;

namespace ClubLibertador.Api.Infrastructure.Auth;

/// <summary>An endpoint that allows anonymous callers, with its rate-limit policy and the reason it is public.</summary>
public sealed record AnonymousEndpoint(string Method, string Pattern, string RateLimitPolicy, string Reason);

/// <summary>
/// Every endpoint that calls <c>AllowAnonymous()</c>. <c>AnonymousEndpointsTests</c> fails when an anonymous
/// endpoint is missing here or an entry has no endpoint.
/// </summary>
public static class AnonymousEndpoints
{
    public static IReadOnlyList<AnonymousEndpoint> All { get; } =
    [
        new("GET", HealthEndpoints.HealthPath, RateLimitPolicies.Default,
            "Delivery health contract: status and version for automation (origin secret required when configured)"),
        new("GET", HealthEndpoints.LivePath, RateLimitPolicies.None,
            "Platform liveness probe; constant answer without dependencies, so not rate limited"),
        new("GET", HealthEndpoints.ReadyPath, RateLimitPolicies.Default,
            "Platform readiness probe; returns only the status"),
        new("GET", "/openapi/{documentName}.json", RateLimitPolicies.Default,
            "API contract for developers; mapped only when OpenApi:Enabled (Development)"),
        new("GET", "/api/v1/plans", RateLimitPolicies.Default,
            "Public pricing shown to visitors before sign-in; the same for everyone, cacheable for 5 minutes"),
        new("POST", ClientErrorsEndpoints.Path, RateLimitPolicies.ClientErrors,
            "The web error reporter must work before sign-in and when the session failed; body limited to 4 KB, only logged"),
        new("POST", "/api/v1/billing/webhooks/mercadopago", RateLimitPolicies.Webhooks,
            "Mercado Pago notifications, authenticated by x-signature; the resource is then re-read from Mercado Pago"),
        new("POST", "/api/v1/devices", RateLimitPolicies.Sensitive,
            "Counter-device pairing (spec 18): the shop's phone has no account; it proves the owner's one-time code (10 minutes, single use), "
            + "Origin check, and gets the device cookie"),
        new("GET", "/api/v1/push/public-key", RateLimitPolicies.Default,
            "VAPID public key, not secret: the browser needs it to subscribe to push notifications (spec 20)"),
    ];

    /// <summary>
    /// The local identity provider's routes (DEC-010): mapped only when <c>DevAuth:Enabled</c>, which the startup guard allows only in
    /// Development; they sign callers in, so they can't require a token. Cookie routes with the <c>Origin</c> check.
    /// </summary>
    public static IReadOnlyList<AnonymousEndpoint> DevAuth { get; } =
    [
        new("POST", DevAuthEndpoints.SignUpPath, RateLimitPolicies.Sensitive, "Local sign-up (Development only): creates a local account"),
        new("POST", DevAuthEndpoints.SignInPath, RateLimitPolicies.Sensitive, "Local sign-in (Development only): email and password"),
        new("POST", DevAuthEndpoints.SessionPath, RateLimitPolicies.DevAuthSession,
            "Local silent renewal (Development only): a new access token for the session cookie"),
        new("POST", DevAuthEndpoints.SignOutPath, RateLimitPolicies.Sensitive, "Local sign-out (Development only): ends the session cookie"),
    ];

    /// <summary>
    /// The local image storage's files (DEC-010): mapped only when <c>Media:Mode = Local</c>, which the startup guard allows only in
    /// Development; <c>&lt;img&gt;</c> tags can't send a bearer token, like Cloudinary's public delivery URLs.
    /// </summary>
    public static IReadOnlyList<AnonymousEndpoint> LocalMedia { get; } =
    [
        new("GET", LocalMediaEndpoints.FilePattern, RateLimitPolicies.Default, "Local image delivery (Development only): promotion images"),
    ];
}
