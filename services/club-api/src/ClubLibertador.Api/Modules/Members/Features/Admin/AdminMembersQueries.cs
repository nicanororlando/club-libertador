using System.Text.RegularExpressions;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Features.Members;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Admin;

/// <summary>Read side of the admin members list and stats; every filter and sort is backed by a <c>members</c> index.</summary>
internal sealed class AdminMembersQueries(IMongoDatabase database)
{
    public const string SortCreatedAt = "createdAt";
    public const string SortEmail = "email";

    private static readonly FilterDefinitionBuilder<MemberDocument> Filter = Builders<MemberDocument>.Filter;

    /// <summary>On <c>subscription.status</c> (not <c>subscription</c>), so the status index serves it.</summary>
    private static readonly FilterDefinition<MemberDocument> NoSubscription =
        new BsonDocumentFilterDefinition<MemberDocument>(new BsonDocument("subscription.status", BsonNull.Value));

    private static readonly ProjectionDefinition<MemberDocument> SummaryFields = Builders<MemberDocument>.Projection
        .Include(m => m.PublicId)
        .Include(m => m.Email)
        .Include(m => m.DisplayName)
        .Include(m => m.IsAdmin)
        .Include(m => m.Subscription)
        .Include(m => m.Complimentary)
        .Include(m => m.CreatedAt);

    private readonly IMongoCollection<MemberDocument> _members = database.GetCollection<MemberDocument>(MembersCollections.Members);

    public async Task<(IReadOnlyList<MemberDocument> Items, long Total)> SearchAsync(
        AdminMemberSearch search, PageRequest page, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var filter = BuildFilter(search, now);
        var items = await _members.Find(filter)
            .Sort(BuildSort(page.Sort))
            .Skip(page.Offset)
            .Limit(page.Limit)
            .Project<MemberDocument>(SummaryFields)
            .ToListAsync(cancellationToken);
        var total = await _members.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        return (items, total);
    }

    public async Task<MemberStatsResponse> StatsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var paid = EntitlementRule.PaidFilter(now);
        var complimentary = EntitlementRule.ComplimentaryFilter(now);
        var total = await _members.CountDocumentsAsync(FilterDefinition<MemberDocument>.Empty, cancellationToken: cancellationToken);
        var entitled = await _members.CountDocumentsAsync(paid | complimentary, cancellationToken: cancellationToken);
        var paying = await _members.CountDocumentsAsync(paid, cancellationToken: cancellationToken);
        var comp = await _members.CountDocumentsAsync(complimentary, cancellationToken: cancellationToken);
        return new MemberStatsResponse(total, entitled, paying, comp);
    }

    internal static FilterDefinition<MemberDocument> BuildFilter(AdminMemberSearch search, DateTimeOffset now)
    {
        var filter = Filter.Empty;
        var key = SearchKey.Normalize(search.Q);
        if (key.Length > 0)
        {
            var prefix = new BsonRegularExpression("^" + Regex.Escape(key));
            filter &= Filter.Regex(m => m.NameKey, prefix) | Filter.Regex(m => m.EmailLower, prefix);
        }

        return search.Status switch
        {
            null => filter,
            AdminMemberStatus.None => filter & NoSubscription,
            AdminMemberStatus.Complimentary => filter & EntitlementRule.ComplimentaryFilter(now),
            var status => filter & Filter.Eq(m => m.Subscription!.Status, ParseStatus(status)),
        };
    }

    internal static SortDefinition<MemberDocument> BuildSort(IReadOnlyList<SortField> fields)
    {
        var sort = Builders<MemberDocument>.Sort;
        var parts = fields.Select(field => field.Field switch
        {
            SortEmail => field.Descending ? sort.Descending(m => m.EmailLower) : sort.Ascending(m => m.EmailLower),
            _ => field.Descending ? sort.Descending(m => m.CreatedAt) : sort.Ascending(m => m.CreatedAt),
        }).ToList();
        parts.Add(sort.Ascending(m => m.PublicId));
        return sort.Combine(parts);
    }

    private static SubscriptionStatus ParseStatus(string status) =>
        UpperSnakeNames.TryParse<SubscriptionStatus>(status, out var parsed)
            ? parsed
            : throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown subscription status.");
}
