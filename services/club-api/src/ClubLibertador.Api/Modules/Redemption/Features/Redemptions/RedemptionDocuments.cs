using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

public enum RedemptionMethod
{
    /// <summary>The member's QR scanned with the counter phone's camera.</summary>
    Qr,

    /// <summary>The two words typed on the counter phone.</summary>
    Words,
}

/// <summary>
/// A recorded redemption (spec 18) with snapshots of the names shown at the counter, so later renames don't rewrite history; at most one per
/// credential (unique <c>credentialId</c>). Erasing the member anonymizes <see cref="MemberId"/> and <see cref="MemberDisplayName"/>.
/// </summary>
[BsonIgnoreExtraElements]
internal sealed class RedemptionDocument
{
    public const string Anonymized = "deleted";

    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string BusinessId { get; set; } = string.Empty;

    public string BusinessName { get; set; } = string.Empty;

    public string PromotionId { get; set; } = string.Empty;

    public string PromotionTitle { get; set; } = string.Empty;

    public string MemberId { get; set; } = string.Empty;

    public string MemberDisplayName { get; set; } = string.Empty;

    public string DeviceId { get; set; } = string.Empty;

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<RedemptionMethod>))]
    public RedemptionMethod Method { get; set; }

    public string CredentialId { get; set; } = string.Empty;

    public DateTime RedeemedAt { get; set; }

    /// <summary>Set when the retention job anonymized it (24 months, spec 22); <c>null</c> before.</summary>
    public DateTime? AnonymizedAt { get; set; }
}

/// <summary>
/// A redemption-limit claim (spec 21): <c>_id</c> is a one-way hash of promotion, member and (per-day limits) business date, so a second
/// redemption inside the limit hits the unique <c>_id</c>; removed by TTL once the limit no longer applies.
/// </summary>
internal sealed class RedemptionClaimDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    public string PromotionId { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }
}

internal static class RedemptionCollections
{
    public const string Redemptions = "redemptions";
    public const string Claims = "redemptionClaims";
}

internal sealed class RedemptionsIndexes : IIndexDefinitions
{
    public const string ByDate = "redeemedAt_publicId";
    public const string ByBusiness = "businessId_redeemedAt_publicId";
    public const string ByPromotion = "promotionId_redeemedAt";
    public const string ByMember = "memberId_redeemedAt";
    public const string Retention = "anonymizedAt_redeemedAt";
    public const string ClaimsTtl = "expiresAt_ttl";

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        await database.GetCollection<BsonDocument>(RedemptionCollections.Redemptions).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("publicId"), new CreateIndexOptions { Name = "publicId_unique", Unique = true }),
                new(keys.Ascending("credentialId"), new CreateIndexOptions { Name = "credentialId_unique", Unique = true }),
                new(keys.Descending("redeemedAt").Ascending("publicId"), new CreateIndexOptions { Name = ByDate }),
                new(keys.Ascending("businessId").Descending("redeemedAt").Ascending("publicId"), new CreateIndexOptions { Name = ByBusiness }),
                new(keys.Ascending("promotionId").Descending("redeemedAt"), new CreateIndexOptions { Name = ByPromotion }),
                new(keys.Ascending("memberId").Descending("redeemedAt"), new CreateIndexOptions { Name = ByMember }),
                new(keys.Ascending("anonymizedAt").Ascending("redeemedAt"), new CreateIndexOptions { Name = Retention }),
            ],
            cancellationToken);
        await database.GetCollection<BsonDocument>(RedemptionCollections.Claims).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(keys.Ascending("expiresAt"), new CreateIndexOptions { Name = ClaimsTtl, ExpireAfter = TimeSpan.Zero }),
            cancellationToken: cancellationToken);
    }
}

/// <summary>A date range [<see cref="From"/>, <see cref="To"/>) in UTC (either open) and an optional business.</summary>
internal sealed record RedemptionFilter(DateTime? From, DateTime? To, string? BusinessId);

/// <summary>Redemptions per business day (<c>yyyy-MM-dd</c> in Buenos Aires).</summary>
internal sealed record DailyRedemptions(string Date, long Count);

internal interface IRedemptionsRepository
{
    Task InsertAsync(RedemptionDocument redemption, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Inserts the claim in the transaction; <c>false</c> when it already exists (the limit is reached).</summary>
    Task<bool> TryClaimAsync(RedemptionClaimDocument claim, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Seed only: inserts redemptions outside a transaction.</summary>
    Task InsertManyAsync(IReadOnlyCollection<RedemptionDocument> redemptions, CancellationToken cancellationToken);

    Task<long> CountAsync(RedemptionFilter filter, CancellationToken cancellationToken);

    Task<long> CountByPromotionAsync(string promotionId, CancellationToken cancellationToken);

    /// <summary>Newest first; the public id breaks ties.</summary>
    Task<IReadOnlyList<RedemptionDocument>> ListAsync(RedemptionFilter filter, int offset, int limit, CancellationToken cancellationToken);

    /// <summary>The business's redemptions since <paramref name="fromUtc"/> grouped by business day (days without any are missing).</summary>
    Task<IReadOnlyList<DailyRedemptions>> CountDailyAsync(string businessId, DateTime fromUtc, CancellationToken cancellationToken);

    /// <summary>The member's redemptions, newest first, bounded (personal-data export).</summary>
    Task<IReadOnlyList<RedemptionDocument>> ListByMemberAsync(string memberId, int limit, CancellationToken cancellationToken);

    Task AnonymizeMemberAsync(string memberId, CancellationToken cancellationToken);
}

internal sealed class RedemptionsRepository(IMongoDatabase database) : IRedemptionsRepository
{
    /// <summary>The club's time zone (<c>BusinessTime</c>) as MongoDB knows it, for grouping by business day.</summary>
    public const string BusinessTimeZone = "America/Argentina/Buenos_Aires";

    private static readonly FilterDefinitionBuilder<RedemptionDocument> Filter = Builders<RedemptionDocument>.Filter;

    private readonly IMongoCollection<RedemptionDocument> _redemptions =
        database.GetCollection<RedemptionDocument>(RedemptionCollections.Redemptions);

    private readonly IMongoCollection<RedemptionClaimDocument> _claims = database.GetCollection<RedemptionClaimDocument>(RedemptionCollections.Claims);

    public Task InsertAsync(RedemptionDocument redemption, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _redemptions.InsertOneAsync(session, redemption, cancellationToken: cancellationToken);

    public async Task<bool> TryClaimAsync(RedemptionClaimDocument claim, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        try
        {
            await _claims.InsertOneAsync(session, claim, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public Task InsertManyAsync(IReadOnlyCollection<RedemptionDocument> redemptions, CancellationToken cancellationToken) =>
        _redemptions.InsertManyAsync(redemptions, cancellationToken: cancellationToken);

    public Task<long> CountAsync(RedemptionFilter filter, CancellationToken cancellationToken) =>
        _redemptions.CountDocumentsAsync(ToFilter(filter), cancellationToken: cancellationToken);

    public Task<long> CountByPromotionAsync(string promotionId, CancellationToken cancellationToken) =>
        _redemptions.CountDocumentsAsync(r => r.PromotionId == promotionId, cancellationToken: cancellationToken);

    public async Task<IReadOnlyList<RedemptionDocument>> ListAsync(
        RedemptionFilter filter, int offset, int limit, CancellationToken cancellationToken) =>
        await _redemptions.Find(ToFilter(filter))
            .SortByDescending(r => r.RedeemedAt)
            .ThenBy(r => r.PublicId)
            .Skip(offset)
            .Limit(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DailyRedemptions>> CountDailyAsync(string businessId, DateTime fromUtc, CancellationToken cancellationToken)
    {
        var day = new BsonDocument("$dateToString", new BsonDocument
        {
            ["format"] = "%Y-%m-%d",
            ["date"] = "$redeemedAt",
            ["timezone"] = BusinessTimeZone,
        });
        var groups = await _redemptions.Aggregate()
            .Match(Filter.Eq(r => r.BusinessId, businessId) & Filter.Gte(r => r.RedeemedAt, fromUtc))
            .Group(new BsonDocument { ["_id"] = day, ["count"] = new BsonDocument("$sum", 1) })
            .ToListAsync(cancellationToken);
        return [.. groups.Select(g => new DailyRedemptions(g["_id"].AsString, g["count"].ToInt64()))];
    }

    public async Task<IReadOnlyList<RedemptionDocument>> ListByMemberAsync(string memberId, int limit, CancellationToken cancellationToken) =>
        await _redemptions.Find(r => r.MemberId == memberId)
            .SortByDescending(r => r.RedeemedAt)
            .Limit(limit)
            .ToListAsync(cancellationToken);

    public Task AnonymizeMemberAsync(string memberId, CancellationToken cancellationToken) =>
        _redemptions.UpdateManyAsync(
            r => r.MemberId == memberId,
            Builders<RedemptionDocument>.Update
                .Set(r => r.MemberId, RedemptionDocument.Anonymized)
                .Set(r => r.MemberDisplayName, RedemptionDocument.Anonymized),
            cancellationToken: cancellationToken);

    private static FilterDefinition<RedemptionDocument> ToFilter(RedemptionFilter filter)
    {
        var query = filter.BusinessId is { } businessId ? Filter.Eq(r => r.BusinessId, businessId) : Filter.Empty;
        if (filter.From is { } from)
        {
            query &= Filter.Gte(r => r.RedeemedAt, from);
        }

        if (filter.To is { } to)
        {
            query &= Filter.Lt(r => r.RedeemedAt, to);
        }

        return query;
    }
}
