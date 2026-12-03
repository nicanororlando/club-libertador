using System.Text.RegularExpressions;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Admin;

/// <summary>
/// Read side of the admin catalog (spec 16): business and promotion lists and the catalog stats. Every filter and sort is backed by an index
/// (<c>status_createdAt_publicId</c>, <c>createdAt_publicId</c>, <c>nameKey</c>, <c>businessId_createdAt</c>, the feed and visibility indexes).
/// </summary>
internal sealed class AdminCatalogQueries(IMongoDatabase database)
{
    public const string SortCreatedAt = "createdAt";
    public const string SortName = "name";

    private static readonly FilterDefinitionBuilder<BusinessDocument> BusinessFilter = Builders<BusinessDocument>.Filter;
    private static readonly FilterDefinitionBuilder<PromotionDocument> PromotionFilter = Builders<PromotionDocument>.Filter;

    private static readonly ProjectionDefinition<PromotionDocument> PromotionFields = Builders<PromotionDocument>.Projection
        .Include(p => p.PublicId)
        .Include(p => p.BusinessId)
        .Include(p => p.Title)
        .Include(p => p.Description)
        .Include(p => p.Image)
        .Include(p => p.ExpiresAt)
        .Include(p => p.Status)
        .Include(p => p.ViewCount)
        .Include(p => p.CreatedAt)
        .Include(p => p.UpdatedAt)
        .Include(p => p.LastEditedByAdmin)
        .Include(p => p.Business.Name);

    private readonly IMongoCollection<BusinessDocument> _businesses = database.GetCollection<BusinessDocument>(CatalogCollections.Businesses);
    private readonly IMongoCollection<PromotionDocument> _promotions = database.GetCollection<PromotionDocument>(PromotionCollections.Promotions);

    public async Task<(IReadOnlyList<BusinessDocument> Items, long Total)> ListBusinessesAsync(
        AdminBusinessSearch search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(page);
        var filter = BuildBusinessFilter(search);
        var items = await _businesses.Find(filter)
            .Sort(BuildBusinessSort(page.Sort))
            .Skip(page.Offset)
            .Limit(page.Limit)
            .ToListAsync(cancellationToken);
        var total = await _businesses.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        return (items, total);
    }

    public async Task<(IReadOnlyList<PromotionDocument> Items, long Total)> ListPromotionsAsync(
        AdminPromotionSearch search, PageRequest page, DateTime now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(page);
        var filter = BuildPromotionFilter(search, now);
        var items = await _promotions.Find(filter)
            .Sort(Builders<PromotionDocument>.Sort.Descending(p => p.CreatedAt).Ascending(p => p.PublicId))
            .Skip(page.Offset)
            .Limit(page.Limit)
            .Project<PromotionDocument>(PromotionFields)
            .ToListAsync(cancellationToken);
        var total = await _promotions.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        return (items, total);
    }

    public async Task<CatalogStatsResponse> StatsAsync(DateTime now, CancellationToken cancellationToken)
    {
        var total = await _businesses.CountDocumentsAsync(BusinessFilter.Empty, cancellationToken: cancellationToken);
        var visible = await _businesses.CountDocumentsAsync(
            BusinessFilter.Eq(b => b.Status, BusinessStatus.Active) & BusinessFilter.Gt(b => b.OwnerBusinessPlanUntil, now),
            cancellationToken: cancellationToken);
        var suspended = await _businesses.CountDocumentsAsync(
            BusinessFilter.Eq(b => b.Status, BusinessStatus.Suspended), cancellationToken: cancellationToken);
        var promotions = await _promotions.CountDocumentsAsync(
            PromotionsRepository.VisibleFilter(new FeedFilter(now, null, null)), cancellationToken: cancellationToken);
        return new CatalogStatsResponse(total, visible, suspended, promotions);
    }

    internal static FilterDefinition<BusinessDocument> BuildBusinessFilter(AdminBusinessSearch search)
    {
        var filter = BusinessFilter.Empty;
        if (UpperSnakeNames.TryParse<BusinessStatus>(search.Status, out var status))
        {
            filter &= BusinessFilter.Eq(b => b.Status, status);
        }

        var key = SearchKey.Normalize(search.Q);
        return key.Length > 0 ? filter & BusinessFilter.Regex(b => b.NameKey, new BsonRegularExpression("^" + Regex.Escape(key))) : filter;
    }

    internal static SortDefinition<BusinessDocument> BuildBusinessSort(IReadOnlyList<SortField> fields)
    {
        var sort = Builders<BusinessDocument>.Sort;
        var parts = fields.Select(field => field.Field == SortName
            ? (field.Descending ? sort.Descending(b => b.NameKey) : sort.Ascending(b => b.NameKey))
            : (field.Descending ? sort.Descending(b => b.CreatedAt) : sort.Ascending(b => b.CreatedAt))).ToList();
        parts.Add(sort.Ascending(b => b.PublicId));
        return sort.Combine(parts);
    }

    /// <summary>
    /// <c>ACTIVE</c> means current (not yet expired) and <c>ENDED</c> includes active ones past their expiry, so the filter matches the
    /// status each item shows before the daily end job runs.
    /// </summary>
    internal static FilterDefinition<PromotionDocument> BuildPromotionFilter(AdminPromotionSearch search, DateTime now)
    {
        var filter = string.IsNullOrEmpty(search.BusinessId) ? PromotionFilter.Empty : PromotionFilter.Eq(p => p.BusinessId, search.BusinessId);
        if (!UpperSnakeNames.TryParse<PromotionStatus>(search.Status, out var status))
        {
            return filter;
        }

        var active = PromotionFilter.Eq(p => p.Status, PromotionStatus.Active);
        return filter & status switch
        {
            PromotionStatus.Active => active & PromotionFilter.Gt(p => p.ExpiresAt, now),
            PromotionStatus.Ended => PromotionFilter.Eq(p => p.Status, PromotionStatus.Ended) | (active & PromotionFilter.Lte(p => p.ExpiresAt, now)),
            _ => PromotionFilter.Eq(p => p.Status, status),
        };
    }
}
