using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>Seeds and reads billing records and drains the outbox in the test database.</summary>
internal static class BillingData
{
    public static IMongoCollection<BillingSubscriptionDocument> Subscriptions(this ApiFactory factory) =>
        factory.Database.GetCollection<BillingSubscriptionDocument>(BillingCollections.Subscriptions);

    public static IMongoCollection<BillingPaymentDocument> Payments(this ApiFactory factory) =>
        factory.Database.GetCollection<BillingPaymentDocument>(BillingCollections.Payments);

    /// <summary>A subscription in <paramref name="status"/>, with an authorized preapproval in <see cref="ApiFactory.MercadoPago"/>.</summary>
    public static async Task<BillingSubscriptionDocument> SeedSubscriptionAsync(
        this ApiFactory factory,
        string memberId,
        BillingSubscriptionStatus status = BillingSubscriptionStatus.Active,
        PlanCode plan = PlanCode.Customer,
        Action<BillingSubscriptionDocument>? configure = null)
    {
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var id = Guid.NewGuid().ToString();
        var subscription = new BillingSubscriptionDocument
        {
            PublicId = id,
            MemberId = memberId,
            Plan = plan,
            AmountArs = 5900,
            MpPreapprovalId = factory.MercadoPago.AddAuthorized(id),
            Status = status,
            CreatedAt = now.AddDays(-40),
            UpdatedAt = now,
        };
        configure?.Invoke(subscription);
        await factory.Subscriptions().InsertOneAsync(subscription, cancellationToken: TestContext.Current.CancellationToken);
        return subscription;
    }

    public static Task<BillingSubscriptionDocument> FindSubscriptionAsync(this ApiFactory factory, string checkoutId) =>
        factory.Subscriptions().Find(s => s.PublicId == checkoutId).SingleAsync(TestContext.Current.CancellationToken);

    /// <summary>Dispatches the outbox until nothing is due (handlers may publish further events).</summary>
    public static async Task DrainOutboxAsync(this ApiFactory factory)
    {
        var dispatcher = factory.Get<OutboxDispatcher>();
        for (var pass = 0; pass < 10 && await dispatcher.DispatchPendingAsync(TestContext.Current.CancellationToken) > 0; pass++)
        {
        }
    }

    public static Task<long> CountEventsAsync(this ApiFactory factory, string type, string memberId) =>
        factory.Database.GetCollection<BsonDocument>("outbox").CountDocumentsAsync(
            new BsonDocument { ["type"] = type, ["payload.memberId"] = memberId }, cancellationToken: TestContext.Current.CancellationToken);
}
