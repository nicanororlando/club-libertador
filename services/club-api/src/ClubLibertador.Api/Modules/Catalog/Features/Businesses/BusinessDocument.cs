using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Businesses;

public enum BusinessStatus
{
    Active,

    /// <summary>Suspended by an admin (spec 16): hidden and not editable.</summary>
    Suspended,
}

/// <summary>A member's business (one per owner); visible while active and its owner holds a business plan (<see cref="IsVisible"/>).</summary>
internal sealed class BusinessDocument
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;
    public const int AddressMaxLength = 160;
    public const int PhoneMaxLength = 30;
    public const int HoursMaxLength = 40;
    public const int SuspendedReasonMaxLength = 200;

    /// <summary>The keys of <see cref="Hours"/>; a missing day is closed.</summary>
    public static readonly IReadOnlyList<string> Days = ["MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY", "SUNDAY"];

    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string OwnerMemberId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string NameKey { get; set; } = string.Empty;

    public string CategoryId { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public Dictionary<string, string> Hours { get; set; } = [];

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<BusinessStatus>))]
    public BusinessStatus Status { get; set; }

    /// <summary>Why an admin suspended it (spec 16, at most <see cref="SuspendedReasonMaxLength"/>); cleared on activation.</summary>
    public string? SuspendedReason { get; set; }

    public DateTime? SuspendedAt { get; set; }

    public string? SuspendedByMemberId { get; set; }

    /// <summary>From <c>BusinessEntitlementChanged</c>: until when the owner holds a business plan; <c>null</c> = none.</summary>
    public DateTime? OwnerBusinessPlanUntil { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    /// <summary>"Touch the parent": incremented by every write to the business and (spec 14) its promotion.</summary>
    public long Version { get; set; }

    /// <summary>Visible at <paramref name="now"/>: active and the owner's business plan still running (no job needed when it ends).</summary>
    public bool IsVisible(DateTime now) => Status == BusinessStatus.Active && OwnerBusinessPlanUntil > now;
}

internal sealed class BusinessesIndexes : IIndexDefinitions
{
    public const string AdminByStatus = "status_createdAt_publicId";
    public const string AdminAll = "createdAt_publicId";

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        await database.GetCollection<BsonDocument>(CatalogCollections.Businesses).Indexes.CreateManyAsync(
            [
                Unique("publicId"),
                Unique("ownerMemberId"),
                new(keys.Ascending("status").Ascending("ownerBusinessPlanUntil"), new CreateIndexOptions { Name = "status_ownerBusinessPlanUntil" }),
                new(keys.Ascending("nameKey"), new CreateIndexOptions { Name = "nameKey" }),
                new(keys.Ascending("status").Descending("createdAt").Ascending("publicId"), new CreateIndexOptions { Name = AdminByStatus }),
                new(keys.Descending("createdAt").Ascending("publicId"), new CreateIndexOptions { Name = AdminAll }),
            ],
            cancellationToken);
    }

    private static CreateIndexModel<BsonDocument> Unique(string field) =>
        new(Builders<BsonDocument>.IndexKeys.Ascending(field), new CreateIndexOptions { Name = $"{field}_unique", Unique = true });
}

internal interface IBusinessesRepository
{
    Task<BusinessDocument?> FindByOwnerAsync(string memberId, CancellationToken cancellationToken);

    Task<BusinessDocument?> FindAsync(string businessId, CancellationToken cancellationToken);

    /// <summary>Inserts the business; <c>false</c> when the owner already has one.</summary>
    Task<bool> TryInsertAsync(BusinessDocument business, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Replaces the editable profile if the business is still at <paramref name="expectedVersion"/>; <c>false</c> otherwise.</summary>
    Task<bool> UpdateProfileAsync(
        string businessId, long expectedVersion, BusinessDocument profile, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Sets the owner's business plan end on their business; <c>false</c> when they have none.</summary>
    Task<bool> SetOwnerBusinessPlanUntilAsync(
        string memberId, DateTime? until, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>
    /// "Touch the parent" (spec 14): increments the business's version inside the caller's transaction while it is active, so promotion writes
    /// conflict with business edits and suspensions; returns the business, or <c>null</c> when it is suspended or gone.
    /// </summary>
    Task<BusinessDocument?> TouchActiveAsync(string businessId, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>"Touch the parent" for an admin's promotion write (spec 16): any status; <c>null</c> when the business is gone.</summary>
    Task<BusinessDocument?> TouchAsync(string businessId, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Suspends the business if it is active (spec 16); returns it suspended, or <c>null</c> when it is missing or already suspended.</summary>
    Task<BusinessDocument?> SuspendAsync(
        string businessId, string reason, string actorMemberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Reactivates the business if it is suspended (spec 16); returns it active, or <c>null</c> when it is missing or already active.</summary>
    Task<BusinessDocument?> ActivateAsync(string businessId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    Task DeleteByOwnerAsync(string memberId, CancellationToken cancellationToken);
}

internal sealed class BusinessesRepository(IMongoDatabase database) : IBusinessesRepository
{
    private static readonly UpdateDefinitionBuilder<BusinessDocument> Update = Builders<BusinessDocument>.Update;

    private readonly IMongoCollection<BusinessDocument> _businesses = database.GetCollection<BusinessDocument>(CatalogCollections.Businesses);

    public async Task<BusinessDocument?> FindByOwnerAsync(string memberId, CancellationToken cancellationToken) =>
        await _businesses.Find(b => b.OwnerMemberId == memberId).FirstOrDefaultAsync(cancellationToken);

    public async Task<BusinessDocument?> FindAsync(string businessId, CancellationToken cancellationToken) =>
        await _businesses.Find(b => b.PublicId == businessId).FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryInsertAsync(BusinessDocument business, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        try
        {
            await _businesses.InsertOneAsync(session, business, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<bool> UpdateProfileAsync(
        string businessId, long expectedVersion, BusinessDocument profile, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var result = await _businesses.UpdateOneAsync(
            session,
            b => b.PublicId == businessId && b.Version == expectedVersion,
            Update.Set(b => b.Name, profile.Name)
                .Set(b => b.NameKey, profile.NameKey)
                .Set(b => b.CategoryId, profile.CategoryId)
                .Set(b => b.Address, profile.Address)
                .Set(b => b.Phone, profile.Phone)
                .Set(b => b.Hours, profile.Hours)
                .Set(b => b.UpdatedAt, now)
                .Inc(b => b.Version, 1),
            cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    public async Task<bool> SetOwnerBusinessPlanUntilAsync(
        string memberId, DateTime? until, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var result = await _businesses.UpdateOneAsync(
            session,
            b => b.OwnerMemberId == memberId,
            Update.Set(b => b.OwnerBusinessPlanUntil, until).Set(b => b.UpdatedAt, now).Inc(b => b.Version, 1),
            cancellationToken: cancellationToken);
        return result.MatchedCount > 0;
    }

    public async Task<BusinessDocument?> TouchActiveAsync(string businessId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        await _businesses.FindOneAndUpdateAsync(
            session,
            Builders<BusinessDocument>.Filter.Where(b => b.PublicId == businessId && b.Status == BusinessStatus.Active),
            Update.Inc(b => b.Version, 1),
            new FindOneAndUpdateOptions<BusinessDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

    public async Task<BusinessDocument?> TouchAsync(string businessId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        await _businesses.FindOneAndUpdateAsync(
            session,
            Builders<BusinessDocument>.Filter.Where(b => b.PublicId == businessId),
            Update.Inc(b => b.Version, 1),
            new FindOneAndUpdateOptions<BusinessDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

    public async Task<BusinessDocument?> SuspendAsync(
        string businessId, string reason, string actorMemberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        await _businesses.FindOneAndUpdateAsync(
            session,
            Builders<BusinessDocument>.Filter.Where(b => b.PublicId == businessId && b.Status == BusinessStatus.Active),
            Update.Set(b => b.Status, BusinessStatus.Suspended)
                .Set(b => b.SuspendedReason, reason)
                .Set(b => b.SuspendedAt, now)
                .Set(b => b.SuspendedByMemberId, actorMemberId)
                .Set(b => b.UpdatedAt, now)
                .Inc(b => b.Version, 1),
            new FindOneAndUpdateOptions<BusinessDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

    public async Task<BusinessDocument?> ActivateAsync(string businessId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        await _businesses.FindOneAndUpdateAsync(
            session,
            Builders<BusinessDocument>.Filter.Where(b => b.PublicId == businessId && b.Status == BusinessStatus.Suspended),
            Update.Set(b => b.Status, BusinessStatus.Active)
                .Unset(b => b.SuspendedReason)
                .Unset(b => b.SuspendedAt)
                .Unset(b => b.SuspendedByMemberId)
                .Set(b => b.UpdatedAt, now)
                .Inc(b => b.Version, 1),
            new FindOneAndUpdateOptions<BusinessDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

    public Task DeleteByOwnerAsync(string memberId, CancellationToken cancellationToken) =>
        _businesses.DeleteOneAsync(b => b.OwnerMemberId == memberId, cancellationToken);
}
