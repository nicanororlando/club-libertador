namespace ClubLibertador.Api.Infrastructure.RateLimiting;

public static class RateLimitPolicies
{
    /// <summary>300 requests per minute per member (or per IP when anonymous); every <c>/api</c> route by default.</summary>
    public const string Default = "default";

    /// <summary>5 requests per minute per IP, for abuse-prone anonymous routes; fails closed (503) when the limiter is unavailable.</summary>
    public const string Sensitive = "sensitive";

    /// <summary>1 request per minute per member: resending the verification email; fails closed.</summary>
    public const string VerificationEmail = "verification-email";

    /// <summary>10 requests per minute per IP: the web error reporter (anonymous); fails closed.</summary>
    public const string ClientErrors = "client-errors";

    /// <summary>3 requests per hour per member: the personal-data export; fails closed.</summary>
    public const string AccountExport = "account-export";

    /// <summary>3 requests per hour per member: account deletion requests; fails closed.</summary>
    public const string AccountDeletion = "account-deletion";

    /// <summary>5 requests per minute per member: checkout, pause, resume and cancel of the subscription (spec 09); fails closed.</summary>
    public const string Billing = "billing";

    /// <summary>600 requests per minute per IP: Mercado Pago notifications (its ranges aren't allowlisted); fails open, the signature protects it.</summary>
    public const string Webhooks = "webhooks";

    /// <summary>10 requests per minute per member: promotion image upload tickets (spec 14); fails closed.</summary>
    public const string ImageUploads = "image-uploads";

    /// <summary>12 requests per minute per member: live credentials (spec 17; the app renews every 25 s); fails closed.</summary>
    public const string Credentials = "credentials";

    /// <summary>10 requests per hour per member: counter-device pairing codes (spec 18); fails closed.</summary>
    public const string DevicePairingCodes = "device-pairing-codes";

    /// <summary>30 requests per minute per counter device (its subject is <c>device:{id}</c>): redemptions (spec 18); fails closed.</summary>
    public const string Redemptions = "redemptions";

    /// <summary>10 requests per hour per member: push subscription registrations (spec 20); fails closed.</summary>
    public const string PushSubscriptions = "push-subscriptions";

    /// <summary>5 requests per minute per member: the admin redemption CSV (spec 19); fails closed.</summary>
    public const string RedemptionsExport = "redemptions-export";

    /// <summary>
    /// Not a route policy: two-word attempts per counter device. Each attempt holds a permit while it is verified and keeps it only when the
    /// words are wrong, so 5 failures in a 10-minute window lock the words on the device (spec 18).
    /// </summary>
    public const string WordFailuresPerDevice = "word-failures-device";

    /// <summary>Not a route policy: the same across a business's devices, 20 failures in a 10-minute window lock its words (spec 18).</summary>
    public const string WordFailuresPerBusiness = "word-failures-business";

    /// <summary>60 requests per minute per IP: the local identity provider's silent renewal, called on every page load (Development only); fails open.</summary>
    public const string DevAuthSession = "dev-auth-session";

    /// <summary>Not rate limited: only for probes that must not depend on MongoDB.</summary>
    public const string None = "none";
}

public enum RateLimitPartition
{
    MemberOrIp,
    Ip,
}

public sealed class RateLimitPolicyOptions
{
    public int PermitLimit { get; set; }

    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

    public RateLimitPartition Partition { get; set; } = RateLimitPartition.MemberOrIp;

    /// <summary>
    /// When the limiter's store doesn't answer: <c>false</c> lets the request through (availability first),
    /// <c>true</c> rejects it with 503 <c>dependency_unavailable</c> (abuse-prone routes; security.md A10 "fail closed").
    /// </summary>
    public bool FailClosed { get; set; }
}

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>How long a request waits for the limiter's store before failing open or closed (2 s; tests on a loaded machine raise it).</summary>
    public TimeSpan StoreTimeout { get; set; } = TimeSpan.FromSeconds(2);

    public IDictionary<string, RateLimitPolicyOptions> Policies { get; } =
        new Dictionary<string, RateLimitPolicyOptions>(StringComparer.Ordinal)
        {
            [RateLimitPolicies.Default] = new() { PermitLimit = 300, Partition = RateLimitPartition.MemberOrIp },
            [RateLimitPolicies.Sensitive] = new() { PermitLimit = 5, Partition = RateLimitPartition.Ip, FailClosed = true },
            [RateLimitPolicies.VerificationEmail] = new() { PermitLimit = 1, Partition = RateLimitPartition.MemberOrIp, FailClosed = true },
            [RateLimitPolicies.ClientErrors] = new() { PermitLimit = 10, Partition = RateLimitPartition.Ip, FailClosed = true },
            [RateLimitPolicies.Billing] = new() { PermitLimit = 5, Partition = RateLimitPartition.MemberOrIp, FailClosed = true },
            [RateLimitPolicies.Webhooks] = new() { PermitLimit = 600, Partition = RateLimitPartition.Ip },
            [RateLimitPolicies.DevAuthSession] = new() { PermitLimit = 60, Partition = RateLimitPartition.Ip },
            [RateLimitPolicies.ImageUploads] = new() { PermitLimit = 10, Partition = RateLimitPartition.MemberOrIp, FailClosed = true },
            [RateLimitPolicies.Credentials] = new() { PermitLimit = 12, Partition = RateLimitPartition.MemberOrIp, FailClosed = true },
            [RateLimitPolicies.DevicePairingCodes] = new()
            {
                PermitLimit = 10,
                Window = TimeSpan.FromHours(1),
                Partition = RateLimitPartition.MemberOrIp,
                FailClosed = true,
            },
            [RateLimitPolicies.Redemptions] = new() { PermitLimit = 30, Partition = RateLimitPartition.MemberOrIp, FailClosed = true },
            [RateLimitPolicies.PushSubscriptions] = new()
            {
                PermitLimit = 10,
                Window = TimeSpan.FromHours(1),
                Partition = RateLimitPartition.MemberOrIp,
                FailClosed = true,
            },
            [RateLimitPolicies.RedemptionsExport] = new() { PermitLimit = 5, Partition = RateLimitPartition.MemberOrIp, FailClosed = true },
            [RateLimitPolicies.WordFailuresPerDevice] = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), FailClosed = true },
            [RateLimitPolicies.WordFailuresPerBusiness] = new() { PermitLimit = 20, Window = TimeSpan.FromMinutes(10), FailClosed = true },
            [RateLimitPolicies.AccountExport] = new()
            {
                PermitLimit = 3,
                Window = TimeSpan.FromHours(1),
                Partition = RateLimitPartition.MemberOrIp,
                FailClosed = true,
            },
            [RateLimitPolicies.AccountDeletion] = new()
            {
                PermitLimit = 3,
                Window = TimeSpan.FromHours(1),
                Partition = RateLimitPartition.MemberOrIp,
                FailClosed = true,
            },
        };
}

public sealed record RateLimitDecision(bool IsAllowed, TimeSpan RetryAfter)
{
    public static RateLimitDecision Allowed { get; } = new(true, TimeSpan.Zero);
}

/// <summary>
/// The answer of <see cref="IRateLimiter.TryReserveAsync"/>: when allowed, a permit held in the window's counter
/// (<paramref name="CounterKey"/>) until it is given back with <see cref="IRateLimiter.ReleaseAsync"/>.
/// </summary>
public sealed record RateLimitReservation(bool IsAllowed, TimeSpan RetryAfter, string CounterKey);

/// <summary>A fixed-window limiter shared by every replica.</summary>
public interface IRateLimiter
{
    Task<RateLimitDecision> TryAcquireAsync(string policy, string partitionKey, CancellationToken cancellationToken);

    /// <summary>
    /// Takes a permit only while the window has room, in one atomic update, so parallel callers never hold more than the limit; a refused
    /// call counts nothing. For lockouts that count only failures: reserve before the attempt, release when it didn't fail.
    /// </summary>
    Task<RateLimitReservation> TryReserveAsync(string policy, string partitionKey, CancellationToken cancellationToken);

    /// <summary>Gives back the permit of an allowed <paramref name="reservation"/> (in the window it was taken in).</summary>
    Task ReleaseAsync(RateLimitReservation reservation, CancellationToken cancellationToken);
}

/// <summary>Endpoint metadata naming the rate-limit policy of a route.</summary>
public sealed record RateLimitMetadata(string Policy);

public static class RateLimitEndpointExtensions
{
    public static TBuilder RequireRateLimit<TBuilder>(this TBuilder builder, string policy)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RateLimitMetadata(policy));
}
