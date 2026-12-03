using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

/// <summary>
/// Ended and deleted promotions are kept 12 months after they ended (spec 22), then deleted with their image. When the image storage is
/// unavailable the job stops (failure metric, alert) after deleting what it could; the rest is retried the next night.
/// </summary>
internal sealed class CatalogRetentionJob(IMongoDatabase database, IImageStorage storage) : IRetentionJob
{
    public const int RetentionMonths = 12;

    private static readonly PromotionStatus[] Finished = [PromotionStatus.Ended, PromotionStatus.Deleted];

    private readonly IMongoCollection<PromotionDocument> _promotions =
        database.GetCollection<PromotionDocument>(PromotionCollections.Promotions);

    public string Name => "catalog";

    public async Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var cutoff = BusinessTime.AddMonths(run.Now, -RetentionMonths).UtcDateTime;
        long images = 0;
        var promotions = await run.InBatchesAsync(async size =>
        {
            var due = await _promotions
                .Find(Builders<PromotionDocument>.Filter.In(p => p.Status, Finished) & Builders<PromotionDocument>.Filter.Lt(p => p.EndedAt, cutoff))
                .Limit(size)
                .Project(p => new { p.Id, StorageId = p.Image == null ? null : p.Image.StorageId })
                .ToListAsync(cancellationToken);
            var done = new List<MongoDB.Bson.ObjectId>(due.Count);
            try
            {
                foreach (var promotion in due)
                {
                    if (!string.IsNullOrEmpty(promotion.StorageId))
                    {
                        await storage.DeleteAsync(promotion.StorageId, cancellationToken);
                        images++;
                    }

                    done.Add(promotion.Id);
                }
            }
            finally
            {
                if (done.Count > 0)
                {
                    await _promotions.DeleteManyAsync(p => done.Contains(p.Id), CancellationToken.None);
                }
            }

            return done.Count;
        });

        return [new RetentionCount("promotions_deleted", promotions), new RetentionCount("images_deleted", images)];
    }
}

/// <summary>
/// Upload tickets are kept until nothing can arrive under their storage id any more (<see cref="KeptFor"/>: Cloudinary accepts a signed
/// upload for an hour after the ticket's timestamp, confirmation ends after 15 minutes), then deleted. Unless the ticket's image is the one
/// its promotion shows now, the stored object is deleted first: an upload never confirmed, rejected, replaced, or left behind by a failed
/// delete. Deleting a missing object succeeds, so a ticket nobody used costs one call. When the image storage is unavailable the job stops
/// (failure metric, alert) and the remaining tickets wait for the next night.
/// </summary>
internal sealed class ImageUploadsRetentionJob(IMongoDatabase database, IImageStorage storage) : IRetentionJob
{
    public static readonly TimeSpan KeptFor = TimeSpan.FromHours(2);

    private readonly IMongoCollection<ImageUploadDocument> _uploads =
        database.GetCollection<ImageUploadDocument>(PromotionCollections.ImageUploads);

    private readonly IMongoCollection<PromotionDocument> _promotions =
        database.GetCollection<PromotionDocument>(PromotionCollections.Promotions);

    public string Name => "catalog-uploads";

    public async Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var cutoff = (run.Now - KeptFor).UtcDateTime;
        long unused = 0;
        var tickets = await run.InBatchesAsync(async size =>
        {
            var due = await _uploads.Find(u => u.IssuedAt < cutoff)
                .SortBy(u => u.IssuedAt).ThenBy(u => u.StorageId)
                .Limit(size)
                .ToListAsync(cancellationToken);
            var inUse = await ImagesInUseAsync(due, cancellationToken);
            var done = new List<MongoDB.Bson.ObjectId>(due.Count);
            try
            {
                foreach (var upload in due)
                {
                    if (!inUse.Contains(upload.StorageId))
                    {
                        await storage.DeleteAsync(upload.StorageId, cancellationToken);
                        unused++;
                    }

                    done.Add(upload.Id);
                }
            }
            finally
            {
                if (done.Count > 0)
                {
                    await _uploads.DeleteManyAsync(u => done.Contains(u.Id), CancellationToken.None);
                }
            }

            return done.Count;
        });

        return [new RetentionCount("upload_tickets_deleted", tickets), new RetentionCount("unused_uploads_deleted", unused)];
    }

    /// <summary>The storage ids the tickets' promotions show now; a ticket older than <see cref="KeptFor"/> can't be confirmed any more.</summary>
    private async Task<HashSet<string>> ImagesInUseAsync(List<ImageUploadDocument> uploads, CancellationToken cancellationToken)
    {
        var promotionIds = uploads.Select(u => u.PromotionId).Distinct(StringComparer.Ordinal).ToList();
        var current = await _promotions
            .Find(Builders<PromotionDocument>.Filter.In(p => p.PublicId, promotionIds))
            .Project(p => new { StorageId = p.Image == null ? null : p.Image.StorageId })
            .ToListAsync(cancellationToken);
        return current.Where(p => !string.IsNullOrEmpty(p.StorageId)).Select(p => p.StorageId!).ToHashSet(StringComparer.Ordinal);
    }
}

/// <summary>The retention profile's promotions (spec 22): ended 13 months ago, without images, which the next retention run deletes.</summary>
internal sealed class CatalogRetentionSeedContributor(IMongoDatabase database) : ISeedContributor
{
    public string Name => "retention-catalog";

    public string Profile => SeedProfiles.Retention;

    public int Order => SeedOrder.Promotions;

    public int Version => 1;

    public Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endedAt = BusinessTime.AddMonths(context.Now, -(CatalogRetentionJob.RetentionMonths + 1)).UtcDateTime;
        return SeedBulk.InsertMissingAsync(
            database.GetCollection<PromotionDocument>(PromotionCollections.Promotions),
            Enumerable.Range(0, SeedProfiles.RetentionRecords).Select(i => new PromotionDocument
            {
                PublicId = SeedIds.For("retention-promotion", i),
                BusinessId = SeedIds.For("retention-business", 0),
                OwnerMemberId = SeedIds.For("retention-member", 0),
                Title = "Promoción vencida",
                TitleKey = "promocion vencida",
                Status = i == 0 ? PromotionStatus.Deleted : PromotionStatus.Ended,
                ExpiresAt = endedAt,
                EndedAt = endedAt,
                CreatedAt = endedAt.AddDays(-30),
                UpdatedAt = endedAt,
            }),
            cancellationToken);
    }
}
