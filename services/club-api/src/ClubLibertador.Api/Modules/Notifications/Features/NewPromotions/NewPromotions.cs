using System.Diagnostics.Metrics;
using System.Globalization;
using System.Threading.RateLimiting;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Notifications.Features.NewPromotions;

/// <summary>One notification a member got (spec 20): at most one per member per business day (unique), kept 30 days (TTL).</summary>
internal sealed class NotificationLogDocument
{
    public ObjectId Id { get; set; }

    public string MemberId { get; set; } = string.Empty;

    /// <summary>The business date (<c>yyyy-MM-dd</c>, America/Argentina/Buenos_Aires).</summary>
    public string Day { get; set; } = string.Empty;

    public string PromotionId { get; set; } = string.Empty;

    public DateTime SentAt { get; set; }
}

internal interface INotificationLogRepository
{
    /// <summary>Records today's notification for the member; <c>false</c> when they already got one today.</summary>
    Task<bool> TryRecordAsync(NotificationLogDocument entry, CancellationToken cancellationToken);

    /// <summary>The member's notifications (at most 31: one per day, 30 days), newest first.</summary>
    Task<IReadOnlyList<NotificationLogDocument>> ListAsync(string memberId, CancellationToken cancellationToken);

    Task<long> DeleteAllAsync(string memberId, CancellationToken cancellationToken);
}

internal sealed class NotificationLogRepository(IMongoDatabase database) : INotificationLogRepository
{
    private const int MaxEntries = 31;

    private readonly IMongoCollection<NotificationLogDocument> _log =
        database.GetCollection<NotificationLogDocument>(NotificationsCollections.NotificationLog);

    public async Task<bool> TryRecordAsync(NotificationLogDocument entry, CancellationToken cancellationToken)
    {
        try
        {
            await _log.InsertOneAsync(entry, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<NotificationLogDocument>> ListAsync(string memberId, CancellationToken cancellationToken) =>
        await _log.Find(l => l.MemberId == memberId).SortByDescending(l => l.Day).Limit(MaxEntries).ToListAsync(cancellationToken);

    public async Task<long> DeleteAllAsync(string memberId, CancellationToken cancellationToken) =>
        (await _log.DeleteManyAsync(l => l.MemberId == memberId, cancellationToken)).DeletedCount;
}

/// <summary>Paces outgoing pushes (spec 20: 50 per second) across the whole instance.</summary>
internal interface IPushThrottle
{
    ValueTask WaitAsync(CancellationToken cancellationToken);
}

internal sealed class PushThrottle : IPushThrottle, IDisposable
{
    private readonly TokenBucketRateLimiter _limiter;

    public PushThrottle(IOptions<WebPushOptions> options)
        : this(options?.Value.SendsPerSecond ?? throw new ArgumentNullException(nameof(options)), autoReplenish: true)
    {
    }

    /// <summary>Without automatic replenishment (tests), spent tokens never come back.</summary>
    internal PushThrottle(int perSecond, bool autoReplenish) =>
        _limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = perSecond,
            TokensPerPeriod = perSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = int.MaxValue,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = autoReplenish,
        });


    public async ValueTask WaitAsync(CancellationToken cancellationToken)
    {
        using var lease = await _limiter.AcquireAsync(1, cancellationToken);
    }

    public void Dispose() => _limiter.Dispose();
}

internal sealed class NotificationMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _sent = meter.Meter.CreateCounter<long>(
        "club_api.notifications.push", description: "Web push sends by outcome (delivered, gone, failed)");

    public void Record(PushOutcome outcome) =>
        _sent.Add(1, new KeyValuePair<string, object?>("outcome", outcome.ToString().ToLowerInvariant()));
}

/// <summary>
/// Tells the members interested in a new promotion's category (spec 20), from the outbox dispatcher's background, never a request: pages
/// through <see cref="IMemberAudience"/>, skips members without a subscription or already notified today (the log's unique insert decides,
/// so a retried event never notifies twice), and sends one Web Push per subscription, throttled. 404/410 delete the subscription; other
/// failures count, and the fifth in a row deletes it. Does nothing while push is off or the promotion is no longer visible.
/// </summary>
internal sealed partial class PromotionPublishedHandler(
    IMemberAudience audience,
    IBusinessDirectory directory,
    IPushSubscriptionsRepository subscriptions,
    INotificationLogRepository log,
    IPushSender sender,
    IPushThrottle throttle,
    VapidKeyProvider keys,
    BusinessTime businessTime,
    TimeProvider timeProvider,
    NotificationMetrics metrics,
    ILogger<PromotionPublishedHandler> logger) : IEventHandler<PromotionPublished>
{
    public const int BatchSize = 200;

    public async Task HandleAsync(PromotionPublished domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (keys.Keys is null)
        {
            LogPushOff(logger, domainEvent.PromotionId);
            return;
        }

        var message = await MessageAsync(domainEvent, cancellationToken);
        if (message is null)
        {
            LogNotVisible(logger, domainEvent.PromotionId);
            return;
        }

        var day = businessTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var notified = 0;
        string? after = null;
        do
        {
            var batch = await audience.FindNotifiableAsync(domainEvent.CategoryId, after, BatchSize, cancellationToken);
            foreach (var memberId in batch)
            {
                notified += await NotifyAsync(memberId, day, domainEvent.PromotionId, message, cancellationToken) ? 1 : 0;
            }

            after = batch.Count == BatchSize ? batch[^1] : null;
        }
        while (after is not null);

        LogDone(logger, domainEvent.PromotionId, notified);
    }

    private async Task<PushMessage?> MessageAsync(PromotionPublished domainEvent, CancellationToken cancellationToken)
    {
        var business = await directory.GetVisibleAsync(domainEvent.BusinessId, cancellationToken);
        var promotion = await directory.GetVisiblePromotionAsync(domainEvent.BusinessId, cancellationToken);
        return business is null || promotion is null || promotion.PromotionId != domainEvent.PromotionId
            ? null
            : new PushMessage($"{business.Name} publicó una promoción", promotion.Title, $"/promociones/{Uri.EscapeDataString(promotion.PromotionId)}");
    }

    private async Task<bool> NotifyAsync(string memberId, string day, string promotionId, PushMessage message, CancellationToken cancellationToken)
    {
        var targets = await subscriptions.ListAsync(memberId, cancellationToken);
        if (targets.Count == 0)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var entry = new NotificationLogDocument { MemberId = memberId, Day = day, PromotionId = promotionId, SentAt = now };
        if (!await log.TryRecordAsync(entry, cancellationToken))
        {
            return false;
        }

        foreach (var target in targets)
        {
            await throttle.WaitAsync(cancellationToken);
            var outcome = await sender.SendAsync(new PushTarget(target.Endpoint, target.P256dh, target.Auth), message, cancellationToken);
            metrics.Record(outcome);
            await (outcome switch
            {
                PushOutcome.Delivered => subscriptions.MarkDeliveredAsync(target.PublicId, now, cancellationToken),
                PushOutcome.Gone => subscriptions.DeleteByIdAsync(target.PublicId, cancellationToken),
                _ => subscriptions.MarkFailedAsync(target.PublicId, cancellationToken),
            });
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "New-promotion notifications sent; PromotionId={PromotionId} Members={Members}")]
    private static partial void LogDone(ILogger logger, string promotionId, int members);

    [LoggerMessage(Level = LogLevel.Information, Message = "New-promotion notifications skipped, push is off; PromotionId={PromotionId}")]
    private static partial void LogPushOff(ILogger logger, string promotionId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "New-promotion notifications skipped, the promotion is no longer visible; PromotionId={PromotionId}")]
    private static partial void LogNotVisible(ILogger logger, string promotionId);
}

public sealed record PushSubscriptionExport(string PushService, DateTimeOffset CreatedAt, DateTimeOffset ActiveAt);

public sealed record NotificationExport(string Day, string PromotionId, DateTimeOffset SentAt);

public sealed record NotificationsDataExport(IReadOnlyList<PushSubscriptionExport> PushSubscriptions, IReadOnlyList<NotificationExport> Notifications);

/// <summary>The notifications module's personal data (spec 20): subscriptions (push service host only) and the notification log.</summary>
internal sealed class NotificationsPersonalDataSource(IPushSubscriptionsRepository subscriptions, INotificationLogRepository log)
    : IPersonalDataSource
{
    public string Name => "notifications";

    public async Task<object?> ExportAsync(string memberId, CancellationToken cancellationToken)
    {
        var stored = await subscriptions.ListAsync(memberId, cancellationToken);
        var sent = await log.ListAsync(memberId, cancellationToken);
        if (stored.Count == 0 && sent.Count == 0)
        {
            return null;
        }

        return new NotificationsDataExport(
            [.. stored.Select(s => new PushSubscriptionExport(new Uri(s.Endpoint).Host, Utc(s.CreatedAt), Utc(s.ActiveAt)))],
            [.. sent.Select(l => new NotificationExport(l.Day, l.PromotionId, Utc(l.SentAt)))]);
    }

    public async Task EraseAsync(string memberId, CancellationToken cancellationToken)
    {
        await subscriptions.DeleteAllAsync(memberId, cancellationToken);
        await log.DeleteAllAsync(memberId, cancellationToken);
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
