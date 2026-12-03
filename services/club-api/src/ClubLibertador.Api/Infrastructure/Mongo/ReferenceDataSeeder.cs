using ClubLibertador.Api.Infrastructure.Jobs;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

/// <summary>Reference data identified by a stable <c>code</c> (stored as the <c>code</c> element).</summary>
public interface IReferenceDocument
{
    string Code { get; }

    /// <summary>False once the code is no longer configured; such documents are kept because data may reference them.</summary>
    bool Active { get; set; }

    DateTime UpdatedAt { get; set; }
}

public sealed record SeedResult(int Written, int Deactivated, bool Skipped = false);

/// <summary>
/// Upserts configured reference data by <c>code</c> under a job lock: unchanged documents aren't written, and documents
/// whose code is no longer configured are flagged <c>active: false</c>, never deleted.
/// </summary>
public sealed partial class ReferenceDataSeeder<TDocument>(
    IMongoDatabase database,
    IJobLock jobLock,
    TimeProvider timeProvider,
    ILogger<ReferenceDataSeeder<TDocument>> logger)
    where TDocument : IReferenceDocument
{
    /// <summary>Reference collections are small; more documents than this is a configuration error.</summary>
    public const int MaxItems = 500;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);

    public async Task<SeedResult> SeedAsync(string collectionName, IReadOnlyCollection<TDocument> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count > MaxItems || items.Select(i => i.Code).Distinct(StringComparer.Ordinal).Count() != items.Count)
        {
            throw new InvalidOperationException($"Reference data for {collectionName} needs unique codes and at most {MaxItems} items.");
        }

        var lockName = $"seed-{collectionName}";
        if (!await jobLock.TryAcquireAsync(lockName, Lease, cancellationToken))
        {
            LogSkipped(logger, collectionName);
            return new SeedResult(0, 0, Skipped: true);
        }

        try
        {
            var result = await SeedLockedAsync(database.GetCollection<BsonDocument>(collectionName), items, cancellationToken);
            LogSeeded(logger, collectionName, result.Written, result.Deactivated);
            return result;
        }
        finally
        {
            await jobLock.ReleaseAsync(lockName, CancellationToken.None);
        }
    }

    private async Task<SeedResult> SeedLockedAsync(
        IMongoCollection<BsonDocument> collection, IReadOnlyCollection<TDocument> items, CancellationToken cancellationToken)
    {
        var filter = Builders<BsonDocument>.Filter;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var existing = (await collection.Find(FilterDefinition<BsonDocument>.Empty).Limit(MaxItems + 1).ToListAsync(cancellationToken))
            .ToDictionary(d => d["code"].AsString, StringComparer.Ordinal);

        var written = 0;
        foreach (var item in items)
        {
            item.Active = true;
            var fields = item.ToBsonDocument();
            fields.Remove("_id");
            fields.Remove("updatedAt");
            if (existing.TryGetValue(item.Code, out var current) && Matches(current, fields))
            {
                continue;
            }

            fields["updatedAt"] = now;
            await collection.UpdateOneAsync(
                filter.Eq("code", item.Code), new BsonDocument("$set", fields), new UpdateOptions { IsUpsert = true }, cancellationToken);
            written++;
        }

        var removed = await collection.UpdateManyAsync(
            filter.Nin("code", items.Select(i => i.Code)) & filter.Eq("active", true),
            Builders<BsonDocument>.Update.Set("active", false).Set("updatedAt", now),
            cancellationToken: cancellationToken);
        return new SeedResult(written, (int)removed.ModifiedCount);
    }

    private static bool Matches(BsonDocument current, BsonDocument fields) =>
        fields.Names.All(name => current.TryGetValue(name, out var value) && value.Equals(fields[name]));

    [LoggerMessage(Level = LogLevel.Information, Message = "Reference data seeded; Collection={Collection} Written={Written} Deactivated={Deactivated}")]
    private static partial void LogSeeded(ILogger logger, string collection, int written, int deactivated);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reference data seeding skipped, another instance holds the lock; Collection={Collection}")]
    private static partial void LogSkipped(ILogger logger, string collection);
}
