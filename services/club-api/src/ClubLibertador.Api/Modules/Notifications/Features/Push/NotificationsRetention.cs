using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Notifications.Features.Push;

/// <summary>
/// Push subscriptions idle for 180 days (no subscribe and no successful send) are deleted (spec 22); unsubscribed ones and those with 5
/// failures in a row are already gone, and the notification log expires by TTL (30 days).
/// </summary>
internal sealed class NotificationsRetentionJob(IMongoDatabase database) : IRetentionJob
{
    public static readonly TimeSpan IdleLifetime = TimeSpan.FromDays(180);

    private readonly IMongoCollection<PushSubscriptionDocument> _subscriptions =
        database.GetCollection<PushSubscriptionDocument>(NotificationsCollections.PushSubscriptions);

    public string Name => "notifications";

    public async Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var cutoff = (run.Now - IdleLifetime).UtcDateTime;
        var deleted = await run.InBatchesAsync(async size =>
        {
            var idle = await _subscriptions.Find(s => s.ActiveAt < cutoff).Limit(size).Project(s => s.Id).ToListAsync(cancellationToken);
            return idle.Count == 0
                ? 0
                : (int)(await _subscriptions.DeleteManyAsync(s => idle.Contains(s.Id), cancellationToken)).DeletedCount;
        });

        return [new RetentionCount("idle_subscriptions_deleted", deleted)];
    }
}

/// <summary>The retention profile's push subscriptions (spec 22): idle for 181 days, which the next retention run deletes.</summary>
internal sealed class NotificationsRetentionSeedContributor(IMongoDatabase database) : ISeedContributor
{
    public string Name => "retention-notifications";

    public string Profile => SeedProfiles.Retention;

    public int Order => SeedOrder.Redemptions + 50;

    public int Version => 1;

    public Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var idleSince = (context.Now - NotificationsRetentionJob.IdleLifetime).UtcDateTime.AddDays(-1);
        return SeedBulk.InsertMissingAsync(
            database.GetCollection<PushSubscriptionDocument>(NotificationsCollections.PushSubscriptions),
            Enumerable.Range(0, SeedProfiles.RetentionRecords).Select(i => new PushSubscriptionDocument
            {
                PublicId = SeedIds.For("retention-push", i),
                MemberId = SeedIds.For("retention-member", i),
                Endpoint = $"https://fcm.googleapis.com/fcm/send/{SeedIds.For("retention-push", i)}",
                P256dh = "retention-seed",
                Auth = "retention-seed",
                CreatedAt = idleSince,
                ActiveAt = idleSince,
            }),
            cancellationToken);
    }
}
