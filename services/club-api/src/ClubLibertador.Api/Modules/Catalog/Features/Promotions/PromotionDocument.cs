using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Public;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

public enum PromotionStatus
{
    Active,

    /// <summary>Expired (the end job, or replaced by a new one after its expiry).</summary>
    Ended,

    /// <summary>Removed by its owner; kept for counts (redemptions, spec 18), never shown.</summary>
    Deleted,
}

/// <summary>The business's data as members see it with the promotion; rewritten by every business, category and entitlement change.</summary>
internal sealed class PromotionBusiness
{
    public string Name { get; set; } = string.Empty;

    public string CategoryId { get; set; } = string.Empty;

    public string CategoryName { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public Dictionary<string, string> Hours { get; set; } = [];

    public bool Suspended { get; set; }

    public DateTime? OwnerBusinessPlanUntil { get; set; }

    public static PromotionBusiness From(BusinessDocument business, string categoryName)
    {
        ArgumentNullException.ThrowIfNull(business);
        return new PromotionBusiness
        {
            Name = business.Name,
            CategoryId = business.CategoryId,
            CategoryName = categoryName,
            Address = business.Address,
            Phone = business.Phone,
            Hours = business.Hours,
            Suspended = business.Status == BusinessStatus.Suspended,
            OwnerBusinessPlanUntil = business.OwnerBusinessPlanUntil,
        };
    }
}

internal sealed class PromotionImage
{
    public string StorageId { get; set; } = string.Empty;

    /// <summary>The detail-size delivery URL when it was confirmed (responses build theirs from <see cref="StorageId"/>).</summary>
    public string Url { get; set; } = string.Empty;

    public int Width { get; set; }

    public int Height { get; set; }
}

/// <summary>A business's promotion (spec 14); at most one <see cref="PromotionStatus.Active"/> per business, by a unique partial index (DEC-001).</summary>
[BsonIgnoreExtraElements]
internal sealed class PromotionDocument
{
    public const int TitleMinLength = 3;
    public const int TitleMaxLength = 80;
    public const int DescriptionMaxLength = 1000;

    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string BusinessId { get; set; } = string.Empty;

    public string OwnerMemberId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>The title as a search key (<see cref="SearchKey"/>), so a business rename can rebuild <see cref="SearchText"/>.</summary>
    public string TitleKey { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public PromotionImage? Image { get; set; }

    public DateTime ExpiresAt { get; set; }

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<PromotionStatus>))]
    public PromotionStatus Status { get; set; }

    public long ViewCount { get; set; }

    /// <summary>How often each member may redeem it (spec 21); absent in older documents, which read as <see cref="RedemptionLimit.None"/>.</summary>
    [BsonSerializer(typeof(UpperSnakeEnumSerializer<RedemptionLimit>))]
    public RedemptionLimit RedemptionLimit { get; set; }

    public PromotionBusiness Business { get; set; } = new();

    /// <summary>Title and business name, lowercased without accents: what the feed search matches.</summary>
    public string SearchText { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    /// <summary>The last write came from an admin (spec 16), shown to the owner; absent (false) after the owner's own writes.</summary>
    [BsonIgnoreIfDefault]
    public bool LastEditedByAdmin { get; set; }

    public long Version { get; set; }

    /// <summary>Active and not yet expired (the end job may not have run).</summary>
    public bool IsCurrent(DateTime now) => Status == PromotionStatus.Active && ExpiresAt > now;

    /// <summary>
    /// The single visibility rule (specs 15, 18): active, not expired, the business not suspended and its owner's business plan running at
    /// <paramref name="now"/>; <see cref="PromotionsRepository.VisibleFilter"/> is the same rule as a query.
    /// </summary>
    public bool IsVisible(DateTime now) => IsCurrent(now) && !Business.Suspended && Business.OwnerBusinessPlanUntil > now;

    /// <summary>What the owner sees: an active promotion past its expiry is already ended.</summary>
    public PromotionStatus EffectiveStatus(DateTime now) =>
        Status == PromotionStatus.Active && ExpiresAt <= now ? PromotionStatus.Ended : Status;

    public static string SearchTextOf(string titleKey, string businessName) => $"{titleKey} {SearchKey.Normalize(businessName)}";
}

/// <summary>
/// A browser upload ticket (spec 14): the storage id issued to one business for one promotion; single use within
/// <see cref="PromotionsIndexes.UploadLifetime"/>. Kept until <see cref="ImageUploadsRetentionJob"/> has deleted the stored object nobody
/// confirmed, so an abandoned upload is never left without a reference.
/// </summary>
internal sealed class ImageUploadDocument
{
    public ObjectId Id { get; set; }

    public string StorageId { get; set; } = string.Empty;

    public string BusinessId { get; set; } = string.Empty;

    public string PromotionId { get; set; } = string.Empty;

    public DateTime IssuedAt { get; set; }

    public DateTime? UsedAt { get; set; }
}

internal static class PromotionCollections
{
    public const string Promotions = "promotions";
    public const string ImageUploads = "imageUploads";
}

internal sealed class PromotionsIndexes : IIndexDefinitions
{
    public const string ActivePerBusiness = "businessId_active_unique";
    public const string Feed = "feed";
    public const string CategoryFeed = "categoryFeed";
    public const string AdminByStatus = "status_createdAt_publicId";
    public const string AdminAll = "createdAt_publicId";

    /// <summary>The upload cleanup's selection: oldest tickets first.</summary>
    public const string UploadsByAge = "issuedAt_storageId";

    /// <summary>The TTL index tickets expired by before the cleanup job existed; dropped at startup.</summary>
    public const string ReplacedUploadTtl = "issuedAt_ttl";

    /// <summary>How long after it was issued a ticket can still be confirmed.</summary>
    public static readonly TimeSpan UploadLifetime = TimeSpan.FromMinutes(15);

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        await database.GetCollection<BsonDocument>(PromotionCollections.Promotions).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("publicId"), new CreateIndexOptions { Name = "publicId_unique", Unique = true }),
                new(
                    keys.Ascending("businessId"),
                    new CreateIndexOptions<BsonDocument>
                    {
                        Name = ActivePerBusiness,
                        Unique = true,
                        PartialFilterExpression = new BsonDocument("status", "ACTIVE"),
                    }),
                new(
                    keys.Ascending("status").Ascending("business.suspended").Descending("createdAt").Ascending("publicId"),
                    new CreateIndexOptions { Name = Feed }),
                new(
                    keys.Ascending("business.categoryId").Ascending("status").Ascending("business.suspended").Descending("createdAt").Ascending("publicId"),
                    new CreateIndexOptions { Name = CategoryFeed }),
                new(keys.Ascending("status").Ascending("expiresAt"), new CreateIndexOptions { Name = "status_expiresAt" }),
                new(keys.Ascending("status").Ascending("endedAt"), new CreateIndexOptions { Name = "status_endedAt" }),
                new(keys.Ascending("businessId").Descending("createdAt"), new CreateIndexOptions { Name = "businessId_createdAt" }),
                new(keys.Ascending("ownerMemberId"), new CreateIndexOptions { Name = "ownerMemberId" }),
                new(keys.Ascending("status").Descending("createdAt").Ascending("publicId"), new CreateIndexOptions { Name = AdminByStatus }),
                new(keys.Descending("createdAt").Ascending("publicId"), new CreateIndexOptions { Name = AdminAll }),
            ],
            cancellationToken);

        var uploads = database.GetCollection<BsonDocument>(PromotionCollections.ImageUploads).Indexes;
        await DropReplacedUploadTtlAsync(uploads, cancellationToken);
        await uploads.CreateManyAsync(
            [
                new(keys.Ascending("storageId"), new CreateIndexOptions { Name = "storageId_unique", Unique = true }),
                new(keys.Ascending("issuedAt").Ascending("storageId"), new CreateIndexOptions { Name = UploadsByAge }),
            ],
            cancellationToken);
    }

    /// <summary>
    /// Tickets used to expire by TTL 15 minutes after they were issued, which lost the only reference to an upload nobody confirmed. Now
    /// <see cref="ImageUploadsRetentionJob"/> deletes them after their stored object, so a database that still has the TTL index loses it
    /// at every startup (an older version starting meanwhile would create it again).
    /// </summary>
    private static async Task DropReplacedUploadTtlAsync(IMongoIndexManager<BsonDocument> uploads, CancellationToken cancellationToken)
    {
        var existing = await (await uploads.ListAsync(cancellationToken)).ToListAsync(cancellationToken);
        if (!existing.Exists(index => index["name"].AsString == ReplacedUploadTtl))
        {
            return;
        }

        try
        {
            await uploads.DropOneAsync(ReplacedUploadTtl, cancellationToken);
        }
        catch (MongoCommandException exception) when (exception.CodeName == "IndexNotFound")
        {
            // Another replica starting at the same time dropped it first.
        }
    }
}

/// <summary>A page of the visible promotions, filtered by category and search pattern.</summary>
internal sealed record FeedFilter(DateTime Now, string? CategoryId, string? SearchKey);

internal interface IPromotionsRepository
{
    Task<PromotionDocument?> FindAsync(string promotionId, CancellationToken cancellationToken);

    /// <summary>The business's active promotion, else its newest ended one.</summary>
    Task<PromotionDocument?> FindLatestAsync(string businessId, CancellationToken cancellationToken);

    /// <summary>Inserts an active promotion; <c>false</c> when the business already has one (unique index).</summary>
    Task<bool> TryInsertAsync(PromotionDocument promotion, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Ends the business's active promotion if it is past its expiry.</summary>
    Task EndIfExpiredAsync(string businessId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Ends every active promotion past its expiry; returns how many.</summary>
    Task<long> EndExpiredAsync(DateTime now, CancellationToken cancellationToken);

    /// <summary>Replaces title, description and expiry if the promotion is still at <paramref name="expectedVersion"/>.</summary>
    Task<bool> UpdateContentAsync(
        PromotionDocument promotion, long expectedVersion, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Sets the image and who edited last if the promotion is still at <paramref name="expectedVersion"/>.</summary>
    Task<bool> SetImageAsync(
        string promotionId,
        long expectedVersion,
        PromotionImage image,
        bool editedByAdmin,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken);

    Task<bool> MarkDeletedAsync(string promotionId, long expectedVersion, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Copies a suspension or reactivation (spec 16) onto the business's promotions, in the caller's transaction.</summary>
    Task SetBusinessSuspendedAsync(string businessId, bool suspended, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Rewrites the denormalized business (and the search text) on all the business's promotions.</summary>
    Task UpdateBusinessAsync(string businessId, PromotionBusiness business, IClientSessionHandle session, CancellationToken cancellationToken);

    Task SetCategoryNameAsync(string categoryId, string name, IClientSessionHandle session, CancellationToken cancellationToken);

    Task SetOwnerBusinessPlanUntilAsync(string ownerMemberId, DateTime? until, IClientSessionHandle session, CancellationToken cancellationToken);

    Task<PromotionDocument?> FindVisibleAsync(string promotionId, DateTime now, CancellationToken cancellationToken);

    Task<PromotionDocument?> FindVisibleByBusinessAsync(string businessId, DateTime now, CancellationToken cancellationToken);

    /// <summary>A page of visible promotions, newest first, projected to the card's fields, and the total.</summary>
    Task<(IReadOnlyList<PromotionDocument> Items, long Total)> ListVisibleAsync(
        FeedFilter filter, int offset, int limit, CancellationToken cancellationToken);

    Task IncrementViewsAsync(string promotionId, CancellationToken cancellationToken);

    /// <summary>The member's promotions (bounded), for the personal-data export and erasure.</summary>
    Task<IReadOnlyList<PromotionDocument>> ListByOwnerAsync(string ownerMemberId, CancellationToken cancellationToken);

    Task DeleteByOwnerAsync(string ownerMemberId, CancellationToken cancellationToken);
}

internal sealed class PromotionsRepository(IMongoDatabase database) : IPromotionsRepository
{
    public const int MaxPerOwner = 500;

    private static readonly FilterDefinitionBuilder<PromotionDocument> Filter = Builders<PromotionDocument>.Filter;
    private static readonly UpdateDefinitionBuilder<PromotionDocument> Update = Builders<PromotionDocument>.Update;

    private static readonly ProjectionDefinition<PromotionDocument> CardFields = Builders<PromotionDocument>.Projection
        .Include(p => p.PublicId)
        .Include(p => p.BusinessId)
        .Include(p => p.Title)
        .Include(p => p.Description)
        .Include(p => p.Image)
        .Include(p => p.ExpiresAt)
        .Include(p => p.Status)
        .Include(p => p.CreatedAt)
        .Include(p => p.Business.Name)
        .Include(p => p.Business.CategoryId)
        .Include(p => p.Business.CategoryName);

    private readonly IMongoCollection<PromotionDocument> _promotions = database.GetCollection<PromotionDocument>(PromotionCollections.Promotions);

    /// <summary>Newest first; the public id breaks ties, so pages are stable.</summary>
    public static SortDefinition<PromotionDocument> FeedSort { get; } =
        Builders<PromotionDocument>.Sort.Descending(p => p.CreatedAt).Ascending(p => p.PublicId);

    /// <summary><see cref="PromotionDocument.IsVisible"/> as a query, with the feed's optional category and search key.</summary>
    public static FilterDefinition<PromotionDocument> VisibleFilter(FeedFilter feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        var filter = Visible(feed.Now);
        if (feed.CategoryId is { } categoryId)
        {
            filter = Filter.Eq(p => p.Business.CategoryId, categoryId) & filter;
        }

        if (feed.SearchKey is { Length: > 0 } search)
        {
            filter &= Filter.Regex(p => p.SearchText, new BsonRegularExpression(System.Text.RegularExpressions.Regex.Escape(search)));
        }

        return filter;
    }

    public async Task<PromotionDocument?> FindAsync(string promotionId, CancellationToken cancellationToken) =>
        await _promotions.Find(p => p.PublicId == promotionId).FirstOrDefaultAsync(cancellationToken);

    public async Task<PromotionDocument?> FindLatestAsync(string businessId, CancellationToken cancellationToken) =>
        await _promotions.Find(p => p.BusinessId == businessId && p.Status == PromotionStatus.Active).FirstOrDefaultAsync(cancellationToken)
        ?? await _promotions.Find(p => p.BusinessId == businessId && p.Status == PromotionStatus.Ended)
            .SortByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryInsertAsync(PromotionDocument promotion, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        try
        {
            await _promotions.InsertOneAsync(session, promotion, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public Task EndIfExpiredAsync(string businessId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _promotions.UpdateOneAsync(
            session,
            p => p.BusinessId == businessId && p.Status == PromotionStatus.Active && p.ExpiresAt <= now,
            Ended(now),
            cancellationToken: cancellationToken);

    public async Task<long> EndExpiredAsync(DateTime now, CancellationToken cancellationToken) =>
        (await _promotions.UpdateManyAsync(
            p => p.Status == PromotionStatus.Active && p.ExpiresAt <= now, Ended(now), cancellationToken: cancellationToken)).ModifiedCount;

    public async Task<bool> UpdateContentAsync(
        PromotionDocument promotion, long expectedVersion, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        return await UpdateVersionedAsync(
            promotion.PublicId,
            expectedVersion,
            Update.Set(p => p.Title, promotion.Title)
                .Set(p => p.TitleKey, promotion.TitleKey)
                .Set(p => p.Description, promotion.Description)
                .Set(p => p.ExpiresAt, promotion.ExpiresAt)
                .Set(p => p.RedemptionLimit, promotion.RedemptionLimit)
                .Set(p => p.SearchText, promotion.SearchText)
                .Set(p => p.LastEditedByAdmin, promotion.LastEditedByAdmin)
                .Set(p => p.UpdatedAt, now),
            session,
            cancellationToken);
    }

    public Task<bool> SetImageAsync(
        string promotionId,
        long expectedVersion,
        PromotionImage image,
        bool editedByAdmin,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken) =>
        UpdateVersionedAsync(
            promotionId,
            expectedVersion,
            Update.Set(p => p.Image, image).Set(p => p.LastEditedByAdmin, editedByAdmin).Set(p => p.UpdatedAt, now),
            session,
            cancellationToken);

    public Task<bool> MarkDeletedAsync(
        string promotionId, long expectedVersion, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        UpdateVersionedAsync(
            promotionId,
            expectedVersion,
            Update.Set(p => p.Status, PromotionStatus.Deleted).Set(p => p.EndedAt, now).Set(p => p.UpdatedAt, now),
            session,
            cancellationToken);

    public Task UpdateBusinessAsync(string businessId, PromotionBusiness business, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(business);
        // A pipeline, to rebuild searchText from each promotion's titleKey; values are $literal so a "$" in a name is never a field path.
        var update = new BsonDocument("$set", new BsonDocument
        {
            ["business"] = new BsonDocument("$literal", business.ToBsonDocument()),
            ["searchText"] = new BsonDocument(
                "$concat", new BsonArray { "$titleKey", " ", new BsonDocument("$literal", SearchKey.Normalize(business.Name)) }),
        });
        return _promotions.UpdateManyAsync(
            session,
            p => p.BusinessId == businessId,
            new PipelineUpdateDefinition<PromotionDocument>(new[] { update }),
            cancellationToken: cancellationToken);
    }

    public Task SetBusinessSuspendedAsync(string businessId, bool suspended, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _promotions.UpdateManyAsync(
            session, p => p.BusinessId == businessId, Update.Set(p => p.Business.Suspended, suspended), cancellationToken: cancellationToken);

    public Task SetCategoryNameAsync(string categoryId, string name, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _promotions.UpdateManyAsync(
            session, p => p.Business.CategoryId == categoryId, Update.Set(p => p.Business.CategoryName, name), cancellationToken: cancellationToken);

    public Task SetOwnerBusinessPlanUntilAsync(
        string ownerMemberId, DateTime? until, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _promotions.UpdateManyAsync(
            session, p => p.OwnerMemberId == ownerMemberId, Update.Set(p => p.Business.OwnerBusinessPlanUntil, until), cancellationToken: cancellationToken);

    public async Task<PromotionDocument?> FindVisibleAsync(string promotionId, DateTime now, CancellationToken cancellationToken) =>
        await _promotions.Find(Filter.Eq(p => p.PublicId, promotionId) & Visible(now)).FirstOrDefaultAsync(cancellationToken);

    public async Task<PromotionDocument?> FindVisibleByBusinessAsync(string businessId, DateTime now, CancellationToken cancellationToken) =>
        await _promotions.Find(Filter.Eq(p => p.BusinessId, businessId) & Visible(now)).FirstOrDefaultAsync(cancellationToken);

    public async Task<(IReadOnlyList<PromotionDocument> Items, long Total)> ListVisibleAsync(
        FeedFilter filter, int offset, int limit, CancellationToken cancellationToken)
    {
        var query = VisibleFilter(filter);
        var items = await _promotions.Find(query)
            .Sort(FeedSort)
            .Skip(offset)
            .Limit(limit)
            .Project<PromotionDocument>(CardFields)
            .ToListAsync(cancellationToken);
        var total = await _promotions.CountDocumentsAsync(query, cancellationToken: cancellationToken);
        return (items, total);
    }

    public Task IncrementViewsAsync(string promotionId, CancellationToken cancellationToken) =>
        _promotions.UpdateOneAsync(p => p.PublicId == promotionId, Update.Inc(p => p.ViewCount, 1), cancellationToken: cancellationToken);

    public async Task<IReadOnlyList<PromotionDocument>> ListByOwnerAsync(string ownerMemberId, CancellationToken cancellationToken) =>
        await _promotions.Find(p => p.OwnerMemberId == ownerMemberId)
            .SortByDescending(p => p.CreatedAt)
            .Limit(MaxPerOwner)
            .ToListAsync(cancellationToken);

    public Task DeleteByOwnerAsync(string ownerMemberId, CancellationToken cancellationToken) =>
        _promotions.DeleteManyAsync(p => p.OwnerMemberId == ownerMemberId, cancellationToken);

    private static FilterDefinition<PromotionDocument> Visible(DateTime now) =>
        Filter.Eq(p => p.Status, PromotionStatus.Active)
        & Filter.Eq(p => p.Business.Suspended, false)
        & Filter.Gt(p => p.ExpiresAt, now)
        & Filter.Gt(p => p.Business.OwnerBusinessPlanUntil, now);

    private static UpdateDefinition<PromotionDocument> Ended(DateTime now) =>
        Update.Set(p => p.Status, PromotionStatus.Ended).Set(p => p.EndedAt, now).Set(p => p.UpdatedAt, now).Inc(p => p.Version, 1);

    private async Task<bool> UpdateVersionedAsync(
        string promotionId,
        long expectedVersion,
        UpdateDefinition<PromotionDocument> update,
        IClientSessionHandle session,
        CancellationToken cancellationToken)
    {
        var result = await _promotions.UpdateOneAsync(
            session,
            p => p.PublicId == promotionId && p.Version == expectedVersion,
            update.Inc(p => p.Version, 1),
            cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }
}

/// <summary>Upload tickets (<c>imageUploads</c>).</summary>
internal interface IImageUploadsRepository
{
    Task InsertAsync(ImageUploadDocument upload, CancellationToken cancellationToken);

    Task<ImageUploadDocument?> FindAsync(string storageId, CancellationToken cancellationToken);

    /// <summary>Marks the ticket used; <c>false</c> when it was used already.</summary>
    Task<bool> TryUseAsync(string storageId, DateTime now, CancellationToken cancellationToken);
}

internal sealed class ImageUploadsRepository(IMongoDatabase database) : IImageUploadsRepository
{
    private readonly IMongoCollection<ImageUploadDocument> _uploads = database.GetCollection<ImageUploadDocument>(PromotionCollections.ImageUploads);

    public Task InsertAsync(ImageUploadDocument upload, CancellationToken cancellationToken) =>
        _uploads.InsertOneAsync(upload, cancellationToken: cancellationToken);

    public async Task<ImageUploadDocument?> FindAsync(string storageId, CancellationToken cancellationToken) =>
        await _uploads.Find(u => u.StorageId == storageId).FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryUseAsync(string storageId, DateTime now, CancellationToken cancellationToken) =>
        (await _uploads.UpdateOneAsync(
            u => u.StorageId == storageId && u.UsedAt == null,
            Builders<ImageUploadDocument>.Update.Set(u => u.UsedAt, now),
            cancellationToken: cancellationToken)).ModifiedCount > 0;
}
