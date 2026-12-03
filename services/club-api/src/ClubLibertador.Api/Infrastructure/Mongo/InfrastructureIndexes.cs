using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

/// <summary>Collection names of the shared infrastructure (never read by module code).</summary>
internal static class InfrastructureCollections
{
    public const string Outbox = "outbox";
    public const string RateLimits = "rateLimits";
    public const string JobLocks = "jobLocks";
    public const string Migrations = "migrations";
    public const string SeedRuns = "seedRuns";
}

internal sealed class InfrastructureIndexes : IIndexDefinitions
{
    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);

        await CreateAsync(database, InfrastructureCollections.Outbox, cancellationToken,
            Unique("publicId"),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("completedAt").Ascending("occurredAt"),
                new CreateIndexOptions { Name = "completedAt_occurredAt" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("completedAt"),
                new CreateIndexOptions { Name = "completedAt_ttl", ExpireAfter = TimeSpan.FromDays(7) }));

        await CreateAsync(database, InfrastructureCollections.RateLimits, cancellationToken,
            Unique("key"),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("expiresAt"),
                new CreateIndexOptions { Name = "expiresAt_ttl", ExpireAfter = TimeSpan.Zero }));

        await CreateAsync(database, InfrastructureCollections.JobLocks, cancellationToken, Unique("name"));
        await CreateAsync(database, InfrastructureCollections.Migrations, cancellationToken, Unique("id"));
    }

    private static CreateIndexModel<BsonDocument> Unique(string field) =>
        new(Builders<BsonDocument>.IndexKeys.Ascending(field), new CreateIndexOptions { Name = $"{field}_unique", Unique = true });

    private static Task<IEnumerable<string>> CreateAsync(
        IMongoDatabase database, string collection, CancellationToken cancellationToken, params CreateIndexModel<BsonDocument>[] indexes) =>
        database.GetCollection<BsonDocument>(collection).Indexes.CreateManyAsync(indexes, cancellationToken);
}
