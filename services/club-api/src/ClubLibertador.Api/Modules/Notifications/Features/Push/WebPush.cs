using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClubLibertador.Api.Infrastructure;
using ClubLibertador.Api.Infrastructure.Mongo;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Notifications.Features.Push;

public sealed class WebPushOptions
{
    public const string SectionName = "WebPush";
    public const int DefaultSendsPerSecond = 50;

    /// <summary><c>VAPID_PUBLIC_KEY</c>: base64url uncompressed P-256 point. Empty turns push off (Development generates a local pair).</summary>
    public string? PublicKey { get; set; }

    /// <summary><c>VAPID_PRIVATE_KEY</c> (secret store): base64url P-256 scalar; required, and must match, once the public key is set.</summary>
    public string? PrivateKey { get; set; }

    /// <summary><c>VAPID_SUBJECT</c>: the contact push services may use (<c>mailto:</c> or an <c>https:</c> URL).</summary>
    public string? Subject { get; set; }

    /// <summary>Notifications sent per second at most (spec 20: 50).</summary>
    public int SendsPerSecond { get; set; } = DefaultSendsPerSecond;

    internal static void Configure(WebPushOptions options, IConfiguration configuration)
    {
        options.PublicKey = ConfigurationAliases.Get(configuration, $"{SectionName}:PublicKey", "VAPID_PUBLIC_KEY");
        options.PrivateKey = ConfigurationAliases.Get(configuration, $"{SectionName}:PrivateKey", "VAPID_PRIVATE_KEY");
        options.Subject = ConfigurationAliases.Get(configuration, $"{SectionName}:Subject", "VAPID_SUBJECT");
        if (int.TryParse(configuration[$"{SectionName}:SendsPerSecond"], System.Globalization.CultureInfo.InvariantCulture, out var rate))
        {
            options.SendsPerSecond = rate;
        }
    }

    /// <summary>Without a public key push is off; with one, the private key must match it and the subject must be a contact URL.</summary>
    internal static bool IsValid(WebPushOptions options) =>
        options.SendsPerSecond is >= 1 and <= 1000
        && (string.IsNullOrWhiteSpace(options.PublicKey)
            || (!string.IsNullOrWhiteSpace(options.PrivateKey)
                && new VapidKeyPair(options.PublicKey, options.PrivateKey).IsValid()
                && IsContact(options.Subject)));

    internal static bool IsContact(string? subject) =>
        subject is not null
        && (subject.StartsWith("mailto:", StringComparison.Ordinal) && subject.Length > 7
            || (Uri.TryCreate(subject, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps));
}

/// <summary>A generated local VAPID pair (Development without <c>VAPID_PUBLIC_KEY</c>), so restarts keep browser subscriptions valid.</summary>
internal sealed class DevVapidKeyDocument
{
    public const string CurrentId = "current";

    [BsonId]
    public string Id { get; set; } = CurrentId;

    public string PublicKey { get; set; } = string.Empty;

    public string PrivateKey { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// The VAPID keys: <c>VAPID_PUBLIC_KEY</c>, <c>VAPID_PRIVATE_KEY</c> and <c>VAPID_SUBJECT</c> from the configuration (Key Vault when deployed).
/// Only in Development, without them, a pair is loaded from or created in <c>devVapidKeys</c> at startup (the first instance to insert it
/// wins), like the credential key; elsewhere push stays off (<see cref="Keys"/> is <c>null</c>) with a warning until the owner sets them.
/// Caches one VAPID token per push service origin until shortly before it expires.
/// </summary>
internal sealed partial class VapidKeyProvider(
    IOptions<WebPushOptions> options,
    IMongoDatabase database,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<VapidKeyProvider> logger) : IStartupSeed
{
    public const string DevKeysCollection = "devVapidKeys";
    public const string DevSubject = "mailto:admin@club.local";
    private static readonly TimeSpan RenewBefore = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<string, (string Header, DateTimeOffset ExpiresAt)> _tokens = new(StringComparer.Ordinal);

    private VapidKeyPair? _keys = string.IsNullOrWhiteSpace(options.Value.PublicKey)
        ? null
        : new VapidKeyPair(options.Value.PublicKey, options.Value.PrivateKey!);

    /// <summary>The pair in use, or <c>null</c> while push is off.</summary>
    public VapidKeyPair? Keys => _keys;

    public string Subject => options.Value.Subject ?? DevSubject;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (_keys is not null)
        {
            return;
        }

        if (!environment.IsDevelopment())
        {
            LogPushOff(logger);
            return;
        }

        var keys = database.GetCollection<DevVapidKeyDocument>(DevKeysCollection);
        var stored = await keys.Find(k => k.Id == DevVapidKeyDocument.CurrentId).FirstOrDefaultAsync(cancellationToken)
            ?? await CreateAsync(keys, cancellationToken);
        _keys = new VapidKeyPair(stored.PublicKey, stored.PrivateKey);
        LogGeneratedKeys(logger);
    }

    /// <summary>The <c>Authorization</c> header for a push service origin (cached), or <c>null</c> while push is off.</summary>
    public string? AuthorizationFor(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (_keys is not { } keys)
        {
            return null;
        }

        var audience = endpoint.GetLeftPart(UriPartial.Authority);
        var now = timeProvider.GetUtcNow();
        if (_tokens.TryGetValue(audience, out var cached) && cached.ExpiresAt - RenewBefore > now)
        {
            return cached.Header;
        }

        var expiresAt = now + VapidToken.Lifetime;
        var header = VapidToken.AuthorizationHeader(VapidToken.Create(keys, Subject, audience, expiresAt), keys);
        _tokens[audience] = (header, expiresAt);
        return header;
    }

    private async Task<DevVapidKeyDocument> CreateAsync(IMongoCollection<DevVapidKeyDocument> keys, CancellationToken cancellationToken)
    {
        var generated = VapidKeyPair.Generate();
        var candidate = new DevVapidKeyDocument
        {
            PublicKey = generated.PublicKey,
            PrivateKey = generated.PrivateKey,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
        };
        try
        {
            await keys.InsertOneAsync(candidate, cancellationToken: cancellationToken);
            return candidate;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return await keys.Find(k => k.Id == DevVapidKeyDocument.CurrentId).FirstOrDefaultAsync(cancellationToken)
                ?? throw new InvalidOperationException("The VAPID key insert conflicted but none exists.", exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "VAPID_PUBLIC_KEY is not set; using the generated local VAPID keys in devVapidKeys (Development only)")]
    private static partial void LogGeneratedKeys(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "VAPID_PUBLIC_KEY is not set; web push notifications are off until the VAPID keys are configured")]
    private static partial void LogPushOff(ILogger logger);
}

/// <summary>What a member's device shows (spec 20); no personal data.</summary>
internal sealed record PushMessage(string Title, string Body, string Url);

internal sealed record PushTarget(string Endpoint, string P256dh, string Auth);

internal enum PushOutcome
{
    Delivered,

    /// <summary>404 or 410: the subscription no longer exists; delete it.</summary>
    Gone,

    /// <summary>Any other failure (rejected, throttled, unavailable, timeout); counted, the subscription is deleted after 5 in a row.</summary>
    Failed,
}

internal interface IPushSender
{
    Task<PushOutcome> SendAsync(PushTarget target, PushMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Sends one encrypted message (RFC 8291, <c>aes128gcm</c>) with VAPID (RFC 8292) to an allowlisted push service: <c>TTL</c> 12 hours,
/// <c>Urgency: normal</c>. A typed client with the standard resilience handler (a <c>POST</c> is never retried); the correlation id isn't
/// forwarded to third-party push services.
/// </summary>
internal sealed partial class WebPushSender(HttpClient http, VapidKeyProvider keys, ILogger<WebPushSender> logger) : IPushSender
{
    public static readonly TimeSpan TimeToLive = TimeSpan.FromHours(12);

    public async Task<PushOutcome> SendAsync(PushTarget target, PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Uri.TryCreate(target.Endpoint, UriKind.Absolute, out var endpoint) || !PushServices.IsAllowed(endpoint)
            || keys.AuthorizationFor(endpoint) is not { } authorization)
        {
            return PushOutcome.Failed;
        }

        var body = WebPushEncryption.Encrypt(JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web), target.P256dh, target.Auth);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.Add("TTL", ((int)TimeToLive.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.Add("Urgency", "normal");
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return Outcome(response.StatusCode, endpoint.Host);
        }
        catch (Exception exception) when (exception is HttpRequestException or TimeoutException
            or Polly.CircuitBreaker.BrokenCircuitException or Polly.Timeout.TimeoutRejectedException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnavailable(logger, exception, endpoint.Host);
            return PushOutcome.Failed;
        }
    }

    private PushOutcome Outcome(HttpStatusCode status, string host)
    {
        if ((int)status is >= 200 and < 300)
        {
            return PushOutcome.Delivered;
        }

        if (status is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return PushOutcome.Gone;
        }

        LogRejected(logger, (int)status, host);
        return PushOutcome.Failed;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Push service rejected a message; Status={Status} Host={Host}")]
    private static partial void LogRejected(ILogger logger, int status, string host);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Push service unavailable; Host={Host}")]
    private static partial void LogUnavailable(ILogger logger, Exception exception, string host);
}

/// <summary>The push services a subscription may point to (SSRF guard, spec 20): https on the default port, known hosts only.</summary>
internal static class PushServices
{
    private static readonly string[] Hosts = ["fcm.googleapis.com", "updates.push.services.mozilla.com"];
    private static readonly string[] HostSuffixes = [".push.apple.com", ".notify.windows.com"];

    public static bool IsAllowed(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps || !endpoint.IsDefaultPort || endpoint.UserInfo.Length > 0)
        {
            return false;
        }

        var host = endpoint.IdnHost.ToLowerInvariant();
        return Hosts.Contains(host, StringComparer.Ordinal)
            || HostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.Ordinal) && host.Length > suffix.Length);
    }

    public static bool IsAllowed(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && IsAllowed(uri);
}
