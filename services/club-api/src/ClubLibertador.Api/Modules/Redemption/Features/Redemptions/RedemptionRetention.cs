using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

/// <summary>
/// Redemptions older than 24 months lose their member identity (spec 22): <c>memberId</c> and <c>memberDisplayName</c> become
/// <c>deleted</c> and <c>credentialId</c> an opaque per-record value (it stays unique); business, promotion, device and time stay, so counts
/// by business, promotion and day don't change. Revoked devices (90 days), credentials, pairing codes and limit claims expire by TTL.
/// </summary>
internal sealed class RedemptionRetentionJob(IMongoDatabase database) : IRetentionJob
{
    public const int RetentionMonths = 24;
    public const string AnonymizedCredentialPrefix = "anonymized:";

    private static readonly FilterDefinitionBuilder<RedemptionDocument> Filter = Builders<RedemptionDocument>.Filter;
    private static readonly UpdateDefinitionBuilder<RedemptionDocument> Update = Builders<RedemptionDocument>.Update;

    private readonly IMongoCollection<RedemptionDocument> _redemptions =
        database.GetCollection<RedemptionDocument>(RedemptionCollections.Redemptions);

    public string Name => "redemption";

    public async Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var now = run.Now.UtcDateTime;
        var cutoff = BusinessTime.AddMonths(run.Now, -RetentionMonths).UtcDateTime;
        var anonymized = await run.InBatchesAsync(async size =>
        {
            var due = await _redemptions
                .Find(Filter.Eq(r => r.AnonymizedAt, null) & Filter.Lt(r => r.RedeemedAt, cutoff))
                .Limit(size)
                .Project(r => new { r.Id, r.PublicId })
                .ToListAsync(cancellationToken);
            if (due.Count == 0)
            {
                return 0;
            }

            var writes = due.Select(r => new UpdateOneModel<RedemptionDocument>(
                Filter.Eq(d => d.Id, r.Id),
                Update.Set(d => d.MemberId, RedemptionDocument.Anonymized)
                    .Set(d => d.MemberDisplayName, RedemptionDocument.Anonymized)
                    .Set(d => d.CredentialId, AnonymizedCredentialPrefix + r.PublicId)
                    .Set(d => d.AnonymizedAt, now)));
            await _redemptions.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false }, cancellationToken);
            return due.Count;
        });

        return [new RetentionCount("anonymized", anonymized)];
    }
}

/// <summary>The retention profile's redemptions (spec 22): a few redeemed 25 months ago, which the next retention run anonymizes.</summary>
internal sealed class RedemptionRetentionSeedContributor(IMongoDatabase database) : ISeedContributor
{
    private readonly IMongoCollection<RedemptionDocument> _redemptions =
        database.GetCollection<RedemptionDocument>(RedemptionCollections.Redemptions);

    public string Name => "retention-redemption";

    public string Profile => SeedProfiles.Retention;

    public int Order => SeedOrder.Redemptions;

    public int Version => 1;

    public Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var redeemedAt = BusinessTime.AddMonths(context.Now, -(RedemptionRetentionJob.RetentionMonths + 1)).UtcDateTime;
        return SeedBulk.InsertMissingAsync(
            _redemptions,
            Enumerable.Range(0, SeedProfiles.RetentionRecords).Select(i => new RedemptionDocument
            {
                PublicId = SeedIds.For("retention-redemption", i),
                BusinessId = SeedIds.For("retention-business", 0),
                BusinessName = "Comercio de prueba de retención",
                PromotionId = SeedIds.For("retention-promotion", 0),
                PromotionTitle = "Promoción vencida",
                MemberId = SeedIds.For("retention-member", i),
                MemberDisplayName = $"Socio de retención {i + 1}",
                DeviceId = SeedIds.For("retention-device", 0),
                CredentialId = SeedIds.For("retention-credential", i),
                RedeemedAt = redeemedAt.AddMinutes(i),
            }),
            cancellationToken);
    }
}
