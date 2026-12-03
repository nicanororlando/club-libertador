using System.Security.Cryptography;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Categories;

/// <summary>
/// A striped lock per category in <c>categoryLocks</c>, taken inside the caller's transaction by writing a lock document, so writes that
/// depend on a category conflict (and retry) instead of racing under snapshot isolation. Business and promotion writes take one of
/// <see cref="Stripes"/> stripes, so they rarely conflict with each other; renames and deletes take every stripe, so they conflict with all
/// of them. Writing the category document itself would serialize every business registration in the category (a hot document).
/// </summary>
internal interface ICategoryLocks
{
    /// <summary>Takes one stripe: conflicts with a concurrent rename or delete of the category, rarely with another shared holder.</summary>
    Task EnterSharedAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Takes every stripe: conflicts with any concurrent holder of the category.</summary>
    Task EnterExclusiveAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Removes the category's lock documents (after the category is deleted), in the caller's transaction.</summary>
    Task RemoveAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken);
}

internal sealed class CategoryLocks(IMongoDatabase database) : ICategoryLocks
{
    public const string Collection = "categoryLocks";
    public const int Stripes = 16;

    private static readonly UpdateDefinition<BsonDocument> Touch = Builders<BsonDocument>.Update.Inc("version", 1L);
    private static readonly UpdateOptions Upsert = new() { IsUpsert = true };

    private readonly IMongoCollection<BsonDocument> _locks = database.GetCollection<BsonDocument>(Collection);

    public Task EnterSharedAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _locks.UpdateOneAsync(
            session, ById(StripeId(categoryId, RandomNumberGenerator.GetInt32(Stripes))), Touch, Upsert, cancellationToken);

    public Task EnterExclusiveAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _locks.BulkWriteAsync(
            session,
            AllStripes(categoryId).Select(id => new UpdateOneModel<BsonDocument>(ById(id), Touch) { IsUpsert = true }),
            cancellationToken: cancellationToken);

    public Task RemoveAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _locks.DeleteManyAsync(
            session, Builders<BsonDocument>.Filter.In("_id", AllStripes(categoryId)), cancellationToken: cancellationToken);

    internal static string StripeId(string categoryId, int stripe) => $"{categoryId}:{stripe:00}";

    private static IEnumerable<string> AllStripes(string categoryId) => Enumerable.Range(0, Stripes).Select(s => StripeId(categoryId, s));

    private static FilterDefinition<BsonDocument> ById(string id) => Builders<BsonDocument>.Filter.Eq("_id", id);
}
