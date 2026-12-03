using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.Webhooks;

/// <summary>A Mercado Pago notification was stored; its handler re-reads the resource from Mercado Pago (never trusting the body).</summary>
public sealed record MercadoPagoNotificationReceived(string NotificationKey, string Type, string DataId) : IDomainEvent;

/// <summary>
/// Mercado Pago's <c>x-signature</c> (<c>ts=…,v1=…</c>): HMAC-SHA256 of <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c> with
/// <c>MERCADOPAGO_WEBHOOK_SECRET</c> (the request-id part only when the header is present; alphanumeric ids lowercased), compared in constant
/// time, with <c>ts</c> (seconds or milliseconds) within <see cref="Tolerance"/> of now.
/// </summary>
internal static class WebhookSignature
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Whether the signature is valid. <paramref name="notificationKey"/> then identifies the signed notification: a hash of exactly what
    /// the signature covers (<c>data.id</c>, <c>x-request-id</c>, <c>ts</c>), so a replay is recognized whatever its unsigned body says.
    /// </summary>
    public static bool TryVerify(string? header, string? requestId, string dataId, string? secret, DateTimeOffset now, out string notificationKey)
    {
        notificationKey = string.Empty;
        if (string.IsNullOrEmpty(header) || string.IsNullOrEmpty(secret))
        {
            return false;
        }

        string? ts = null;
        string? v1 = null;
        foreach (var part in header.Split(','))
        {
            var pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2)
            {
                continue;
            }

            if (pair[0] == "ts")
            {
                ts = pair[1];
            }
            else if (pair[0] == "v1")
            {
                v1 = pair[1];
            }
        }

        if (ts is null || v1 is null || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out var stamp) || !IsFresh(stamp, now))
        {
            return false;
        }

        var manifest = Encoding.UTF8.GetBytes(Manifest(dataId, requestId, ts));
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), manifest);
        byte[] given;
        try
        {
            given = Convert.FromHexString(v1);
        }
        catch (FormatException)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(expected, given))
        {
            return false;
        }

        notificationKey = Convert.ToHexStringLower(SHA256.HashData(manifest));
        return true;
    }

    public static string Manifest(string dataId, string? requestId, string ts)
    {
        var id = dataId.All(char.IsAsciiLetterOrDigit) ? dataId.ToLowerInvariant() : dataId;
        return string.IsNullOrEmpty(requestId) ? $"id:{id};ts:{ts};" : $"id:{id};request-id:{requestId};ts:{ts};";
    }

    /// <summary>A valid header for the manifest (used by tests and the local fake).</summary>
    public static string Sign(string dataId, string? requestId, string secret, DateTimeOffset at)
    {
        var ts = at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(Manifest(dataId, requestId, ts)));
        return $"ts={ts},v1={Convert.ToHexStringLower(hash)}";
    }

    private static bool IsFresh(long stamp, DateTimeOffset now)
    {
        const long MillisecondsThreshold = 100_000_000_000;
        try
        {
            var at = stamp >= MillisecondsThreshold ? DateTimeOffset.FromUnixTimeMilliseconds(stamp) : DateTimeOffset.FromUnixTimeSeconds(stamp);
            return (now - at).Duration() <= Tolerance;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}

/// <summary>
/// Stores a verified notification in <c>billingEvents</c> and its outbox entry in one transaction; a repeated notification key is a
/// duplicate (answered 200, nothing stored). The local fake checkout uses the same entry point (DEC-010).
/// </summary>
internal sealed class WebhookIntake(IBillingEventsRepository events, IMongoUnitOfWork unitOfWork, IOutbox outbox, TimeProvider timeProvider)
{
    /// <summary><c>true</c> when stored, <c>false</c> for a duplicate.</summary>
    public async Task<bool> AcceptAsync(string notificationKey, string type, string? action, string dataId, CancellationToken cancellationToken)
    {
        var notification = new BillingEventDocument
        {
            NotificationKey = notificationKey,
            Type = type,
            Action = action,
            DataId = dataId,
            ReceivedAt = timeProvider.GetUtcNow().UtcDateTime,
        };
        try
        {
            await unitOfWork.RunAsync(
                async session =>
                {
                    await events.InsertAsync(notification, session, cancellationToken);
                    await outbox.AddAsync(new MercadoPagoNotificationReceived(notificationKey, type, dataId), session, cancellationToken);
                },
                cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }
}

/// <summary>Re-reads the notified preapproval or charge from Mercado Pago and applies it; other notification types are ignored.</summary>
internal sealed partial class MercadoPagoNotificationHandler(
    IMercadoPagoGateway gateway,
    BillingService billing,
    IBillingEventsRepository events,
    TimeProvider timeProvider,
    ILogger<MercadoPagoNotificationHandler> logger) : IEventHandler<MercadoPagoNotificationReceived>
{
    public const string PreapprovalType = "subscription_preapproval";
    public const string AuthorizedPaymentType = "subscription_authorized_payment";

    public async Task HandleAsync(MercadoPagoNotificationReceived domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var result = domainEvent.Type switch
        {
            PreapprovalType or "preapproval" => await ApplyPreapprovalAsync(domainEvent.DataId, cancellationToken),
            AuthorizedPaymentType or "authorized_payment" => await ApplyPaymentAsync(domainEvent.DataId, cancellationToken),
            _ => "ignored",
        };
        await events.MarkProcessedAsync(domainEvent.NotificationKey, result, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        LogProcessed(logger, domainEvent.Type, result);
    }

    private async Task<string> ApplyPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken)
    {
        var remote = await gateway.GetPreapprovalAsync(preapprovalId, cancellationToken);
        if (remote is null)
        {
            return "not_found";
        }

        await billing.ApplyPreapprovalAsync(remote, cancellationToken);
        return "applied";
    }

    private async Task<string> ApplyPaymentAsync(string authorizedPaymentId, CancellationToken cancellationToken)
    {
        var remote = await gateway.GetAuthorizedPaymentAsync(authorizedPaymentId, cancellationToken);
        if (remote is null)
        {
            return "not_found";
        }

        await billing.ApplyAuthorizedPaymentAsync(remote, cancellationToken);
        return "applied";
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Mercado Pago notification processed; Type={Type} Result={Result}")]
    private static partial void LogProcessed(ILogger logger, string type, string result);
}

/// <summary><c>POST /api/v1/billing/webhooks/mercadopago</c>: anonymous, authenticated by <c>x-signature</c> (spec 09).</summary>
internal static class WebhookEndpoints
{
    public const string Path = "/api/v1/billing/webhooks/mercadopago";

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, ReceiveAsync)
            .WithTags("Billing webhooks")
            .WithName("receiveMercadoPagoNotification")
            .WithSummary("Receives a Mercado Pago notification; the resource is then re-read from Mercado Pago")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Webhooks)
            .Accepts<object>("application/json")
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status429TooManyRequests);
        return app;
    }

    private static async Task<Ok> ReceiveAsync(
        HttpRequest request,
        WebhookIntake intake,
        IOptions<MercadoPagoOptions> options,
        BillingMetrics metrics,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var notification = await ReadAsync(request, cancellationToken);
        if (notification is null)
        {
            metrics.Webhook("malformed");
            throw new BadRequestException(ErrorCodes.InvalidRequest, "The notification needs a type and data.id.");
        }

        var requestId = request.Headers["x-request-id"].ToString();
        if (!WebhookSignature.TryVerify(
                request.Headers["x-signature"].ToString(), requestId, notification.DataId, options.Value.WebhookSecret, timeProvider.GetUtcNow(), out var key))
        {
            metrics.Webhook("invalid_signature");
            throw new UnauthorizedException(BillingErrorCodes.InvalidSignature, "The notification signature is invalid.");
        }

        var stored = await intake.AcceptAsync(key, notification.Type, notification.Action, notification.DataId, cancellationToken);
        metrics.Webhook(stored ? "accepted" : "duplicate");
        return TypedResults.Ok();
    }

    /// <summary>The type and <c>data.id</c> from the query (as Mercado Pago signs them) or the body, or <c>null</c> when missing or not JSON.</summary>
    private static async Task<Notification?> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        JsonElement body;
        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
            body = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }

        if (body.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var dataId = Text(request.Query["data.id"]) ?? (body.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
            ? Scalar(data, "id")
            : null);
        var type = Text(request.Query["type"]) ?? Scalar(body, "type") ?? Text(request.Query["topic"]);
        return dataId is { Length: > 0 and <= 100 } && type is { Length: > 0 and <= 100 }
            ? new Notification(type, Limit(Scalar(body, "action")), dataId)
            : null;
    }

    private static string? Text(Microsoft.Extensions.Primitives.StringValues value) => value.Count > 0 && value[0] is { Length: > 0 } text ? text : null;

    private static string? Scalar(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    private static string? Limit(string? value) => value is { Length: > 0 and <= 100 } ? value : null;

    private sealed record Notification(string Type, string? Action, string DataId);
}
