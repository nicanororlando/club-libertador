using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

/// <summary>
/// Billing records are kept 10 years (Código Civil y Comercial, art. 328; to confirm with an accountant, spec 22): payments paid more than 10
/// years ago, and cancelled or expired subscriptions last changed more than 10 years ago, are deleted. Mercado Pago notifications expire by
/// TTL (180 days).
/// </summary>
internal sealed class BillingRetentionJob(IMongoDatabase database) : IRetentionJob
{
    public const int RetentionYears = 10;

    private static readonly BillingSubscriptionStatus[] Ended = [BillingSubscriptionStatus.Cancelled, BillingSubscriptionStatus.Expired];

    private readonly IMongoCollection<BillingPaymentDocument> _payments =
        database.GetCollection<BillingPaymentDocument>(BillingCollections.Payments);

    private readonly IMongoCollection<BillingSubscriptionDocument> _subscriptions =
        database.GetCollection<BillingSubscriptionDocument>(BillingCollections.Subscriptions);

    public string Name => "billing";

    public async Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var cutoff = BusinessTime.AddMonths(run.Now, -12 * RetentionYears).UtcDateTime;

        var payments = await run.InBatchesAsync(async size =>
        {
            var due = await _payments.Find(p => p.PaidAt < cutoff).Limit(size).Project(p => p.Id).ToListAsync(cancellationToken);
            return due.Count == 0 ? 0 : (int)(await _payments.DeleteManyAsync(p => due.Contains(p.Id), cancellationToken)).DeletedCount;
        });

        var subscriptions = await run.InBatchesAsync(async size =>
        {
            var due = await _subscriptions
                .Find(Builders<BillingSubscriptionDocument>.Filter.In(s => s.Status, Ended)
                    & Builders<BillingSubscriptionDocument>.Filter.Lt(s => s.UpdatedAt, cutoff))
                .Limit(size)
                .Project(s => s.Id)
                .ToListAsync(cancellationToken);
            return due.Count == 0 ? 0 : (int)(await _subscriptions.DeleteManyAsync(s => due.Contains(s.Id), cancellationToken)).DeletedCount;
        });

        return [new RetentionCount("payments_deleted", payments), new RetentionCount("subscriptions_deleted", subscriptions)];
    }
}

/// <summary>The retention profile's billing records (spec 22): payments and a cancelled subscription from 10 years and a day ago.</summary>
internal sealed class BillingRetentionSeedContributor(IMongoDatabase database) : ISeedContributor
{
    public string Name => "retention-billing";

    public string Profile => SeedProfiles.Retention;

    public int Order => SeedOrder.Billing;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var old = BusinessTime.AddMonths(context.Now, -12 * BillingRetentionJob.RetentionYears).UtcDateTime.AddDays(-1);
        var created = await SeedBulk.InsertMissingAsync(
            database.GetCollection<BillingPaymentDocument>(BillingCollections.Payments),
            Enumerable.Range(0, SeedProfiles.RetentionRecords).Select(i => new BillingPaymentDocument
            {
                PublicId = SeedIds.For("retention-payment", i),
                MemberId = SeedIds.For("retention-member", i),
                SubscriptionId = SeedIds.For("retention-subscription", 0),
                MpPaymentId = SeedIds.For("retention-mp-payment", i),
                Plan = PlanCode.Customer,
                Status = BillingPaymentStatus.Approved,
                PaidAt = old,
                CreatedAt = old,
                UpdatedAt = old,
            }),
            cancellationToken);
        created += await SeedBulk.InsertMissingAsync(
            database.GetCollection<BillingSubscriptionDocument>(BillingCollections.Subscriptions),
            [new BillingSubscriptionDocument
            {
                PublicId = SeedIds.For("retention-subscription", 0),
                MemberId = SeedIds.For("retention-member", 0),
                Plan = PlanCode.Customer,
                Status = BillingSubscriptionStatus.Cancelled,
                CreatedAt = old,
                UpdatedAt = old,
            }],
            cancellationToken);
        return created;
    }
}
