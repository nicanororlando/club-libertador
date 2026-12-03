using System.Diagnostics.Metrics;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

internal static class BillingCollections
{
    public const string Subscriptions = "billingSubscriptions";
    public const string Payments = "billingPayments";
    public const string Events = "billingEvents";

    /// <summary>The member id left on records of a deleted account (spec 10: payments are kept for accounting, anonymized).</summary>
    public const string DeletedMember = "deleted";
}

public enum BillingSubscriptionStatus
{
    Pending,
    Active,
    PastDue,
    Paused,
    Cancelled,
    Expired,
}

public enum BillingPaymentStatus
{
    Approved,
    Rejected,
    Refunded,
}

/// <summary>One checkout and the Mercado Pago subscription ("preapproval") it became; the public id is the <c>external_reference</c>.</summary>
internal sealed class BillingSubscriptionDocument
{
    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string MemberId { get; set; } = string.Empty;

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<PlanCode>))]
    public PlanCode Plan { get; set; }

    /// <summary>The plan's price at checkout; later price changes don't touch existing subscriptions.</summary>
    public int AmountArs { get; set; }

    public string? MpPreapprovalId { get; set; }

    /// <summary>Mercado Pago's <c>init_point</c>, where the member pays.</summary>
    public string? CheckoutUrl { get; set; }

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<BillingSubscriptionStatus>))]
    public BillingSubscriptionStatus Status { get; set; }

    /// <summary>The end of the free months (the preapproval's <c>start_date</c>) when the checkout included the trial.</summary>
    public DateTime? TrialEndsAt { get; set; }

    public DateTime? PausedUntil { get; set; }

    public DateTime? PaidThrough { get; set; }

    public DateTime? NextPaymentDate { get; set; }

    public DateTime? AccessUntil { get; set; }

    /// <summary>The subscription a plan change replaces; cancelled when this one is authorized.</summary>
    public string? ReplacesSubscriptionId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public long Version { get; set; }

    public bool IsLive => Status is BillingSubscriptionStatus.Active or BillingSubscriptionStatus.PastDue or BillingSubscriptionStatus.Paused;
}

/// <summary>One charge of a subscription; <c>mpPaymentId</c> is Mercado Pago's authorized payment id.</summary>
internal sealed class BillingPaymentDocument
{
    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string MemberId { get; set; } = string.Empty;

    public string SubscriptionId { get; set; } = string.Empty;

    public string MpPaymentId { get; set; } = string.Empty;

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<PlanCode>))]
    public PlanCode Plan { get; set; }

    public int AmountArs { get; set; }

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<BillingPaymentStatus>))]
    public BillingPaymentStatus Status { get; set; }

    public DateTime PaidAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// A received Mercado Pago notification, kept 180 days. Deduplicated by <see cref="NotificationKey"/>: a hash of the values its signature
/// covers (<c>WebhookSignature.TryVerify</c>), never the unsigned id in the body.
/// </summary>
internal sealed class BillingEventDocument
{
    public ObjectId Id { get; set; }

    public string NotificationKey { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string? Action { get; set; }

    public string DataId { get; set; } = string.Empty;

    public DateTime ReceivedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public string? Result { get; set; }
}

internal sealed class BillingIndexes : IIndexDefinitions
{
    public static readonly TimeSpan NotificationLifetime = TimeSpan.FromDays(180);

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;

        await database.GetCollection<BsonDocument>(BillingCollections.Subscriptions).Indexes.CreateManyAsync(
            [
                Unique("publicId"),
                new(keys.Ascending("mpPreapprovalId"), new CreateIndexOptions<BsonDocument>
                {
                    Name = "mpPreapprovalId_unique",
                    Unique = true,
                    PartialFilterExpression = Builders<BsonDocument>.Filter.Type("mpPreapprovalId", BsonType.String),
                }),
                new(keys.Ascending("memberId").Ascending("status"), new CreateIndexOptions { Name = "memberId_status" }),
                new(keys.Ascending("memberId").Descending("createdAt").Ascending("publicId"),
                    new CreateIndexOptions { Name = "memberId_createdAt_publicId" }),
                new(keys.Ascending("status").Ascending("pausedUntil").Ascending("publicId"),
                    new CreateIndexOptions { Name = "status_pausedUntil_publicId" }),
                new(keys.Ascending("status").Ascending("createdAt").Ascending("publicId"),
                    new CreateIndexOptions { Name = "status_createdAt_publicId" }),
                new(keys.Ascending("status").Ascending("updatedAt"), new CreateIndexOptions { Name = "status_updatedAt" }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(BillingCollections.Payments).Indexes.CreateManyAsync(
            [
                Unique("publicId"),
                Unique("mpPaymentId"),
                new(keys.Ascending("memberId").Descending("paidAt").Ascending("publicId"), new CreateIndexOptions { Name = "memberId_paidAt_publicId" }),
                new(keys.Ascending("paidAt"), new CreateIndexOptions { Name = "paidAt" }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(BillingCollections.Events).Indexes.CreateManyAsync(
            [
                Unique("notificationKey"),
                new(keys.Ascending("dataId"), new CreateIndexOptions { Name = "dataId" }),
                new(keys.Ascending("receivedAt"), new CreateIndexOptions { Name = "receivedAt_ttl", ExpireAfter = NotificationLifetime }),
            ],
            cancellationToken);
    }

    private static CreateIndexModel<BsonDocument> Unique(string field) =>
        new(Builders<BsonDocument>.IndexKeys.Ascending(field), new CreateIndexOptions { Name = $"{field}_unique", Unique = true });
}

/// <summary><c>billing_webhooks_total{result}</c>, <c>billing_payment_failed_total</c> and <c>billing_mp_errors_total</c> (spec 09).</summary>
internal sealed class BillingMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _webhooks = meter.Meter.CreateCounter<long>(
        "club_api.billing.webhooks", description: "Mercado Pago notifications received, by result");

    private readonly Counter<long> _paymentFailed = meter.Meter.CreateCounter<long>(
        "club_api.billing.payment_failed", description: "Subscription charges rejected");

    private readonly Counter<long> _mpErrors = meter.Meter.CreateCounter<long>(
        "club_api.billing.mp_errors", description: "Mercado Pago calls that failed or timed out");

    public void Webhook(string result) => _webhooks.Add(1, new KeyValuePair<string, object?>("result", result));

    public void PaymentFailed() => _paymentFailed.Add(1);

    public void MercadoPagoError() => _mpErrors.Add(1);
}
