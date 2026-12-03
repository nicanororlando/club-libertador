using ClubLibertador.Api.Infrastructure.Mongo;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.RateLimiting;

internal sealed class RateLimitDocument
{
    public ObjectId Id { get; set; }

    public string Key { get; set; } = string.Empty;

    public DateTime Window { get; set; }

    public int Count { get; set; }

    public DateTime ExpiresAt { get; set; }
}

/// <summary>
/// Counts requests per window in <c>rateLimits</c> with an atomic <c>$inc</c> upsert (reservations: only while below the limit); TTL removes
/// old windows.
/// </summary>
internal sealed class MongoRateLimiter(
    IMongoDatabase database,
    TimeProvider timeProvider,
    IOptions<RateLimitingOptions> options) : IRateLimiter
{
    private const int DuplicateKey = 11000;

    private readonly IMongoCollection<RateLimitDocument> _counters =
        database.GetCollection<RateLimitDocument>(InfrastructureCollections.RateLimits);

    public async Task<RateLimitDecision> TryAcquireAsync(string policy, string partitionKey, CancellationToken cancellationToken)
    {
        var (key, windowStart, windowEnd, now, settings) = Window(policy, partitionKey);
        var count = await IncrementAsync(key, windowStart.UtcDateTime, windowEnd.UtcDateTime, cancellationToken);
        return count <= settings.PermitLimit
            ? RateLimitDecision.Allowed
            : new RateLimitDecision(false, windowEnd - now);
    }

    public async Task<RateLimitReservation> TryReserveAsync(string policy, string partitionKey, CancellationToken cancellationToken)
    {
        var (key, windowStart, windowEnd, now, settings) = Window(policy, partitionKey);
        var reserved = await IncrementBelowAsync(key, settings.PermitLimit, windowStart.UtcDateTime, windowEnd.UtcDateTime, cancellationToken);
        return new RateLimitReservation(reserved, reserved ? TimeSpan.Zero : windowEnd - now, key);
    }

    public async Task ReleaseAsync(RateLimitReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (reservation.IsAllowed)
        {
            await _counters.UpdateOneAsync(
                c => c.Key == reservation.CounterKey && c.Count > 0,
                Builders<RateLimitDocument>.Update.Inc(c => c.Count, -1),
                cancellationToken: cancellationToken);
        }
    }

    private (string Key, DateTimeOffset Start, DateTimeOffset End, DateTimeOffset Now, RateLimitPolicyOptions Settings) Window(
        string policy, string partitionKey)
    {
        if (!options.Value.Policies.TryGetValue(policy, out var settings))
        {
            throw new InvalidOperationException($"Unknown rate-limit policy '{policy}'.");
        }

        var now = timeProvider.GetUtcNow();
        var windowStart = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % settings.Window.Ticks), TimeSpan.Zero);
        return ($"{policy}:{partitionKey}:{windowStart.ToUnixTimeSeconds()}", windowStart, windowStart + settings.Window, now, settings);
    }

    private async Task<int> IncrementAsync(string key, DateTime window, DateTime expiresAt, CancellationToken cancellationToken)
    {
        var update = CountOne(window, expiresAt);
        var findOptions = new FindOneAndUpdateOptions<RateLimitDocument>
        {
            IsUpsert = true,
            ReturnDocument = ReturnDocument.After,
        };

        try
        {
            return (await _counters.FindOneAndUpdateAsync(c => c.Key == key, update, findOptions, cancellationToken)).Count;
        }
        catch (MongoCommandException exception) when (exception.Code == DuplicateKey)
        {
            // Two replicas inserted the same window at once; the document exists now.
            return (await _counters.FindOneAndUpdateAsync(c => c.Key == key, update, findOptions, cancellationToken)).Count;
        }
    }

    /// <summary>
    /// Counts one more only while the counter is below <paramref name="limit"/>. A full counter doesn't match the filter, so the upsert tries
    /// to insert a second document for the key and the unique index refuses it: that duplicate key is the "window is full" answer. The first
    /// callers of a new window collide the same way, so a duplicate is looked at once more before it means full.
    /// </summary>
    private async Task<bool> IncrementBelowAsync(string key, int limit, DateTime window, DateTime expiresAt, CancellationToken cancellationToken)
    {
        var update = CountOne(window, expiresAt);
        var upsert = new UpdateOptions { IsUpsert = true };
        return await TryOnceAsync() || await TryOnceAsync();

        async Task<bool> TryOnceAsync()
        {
            try
            {
                await _counters.UpdateOneAsync(c => c.Key == key && c.Count < limit, update, upsert, cancellationToken);
                return true;
            }
            catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        }
    }

    private static UpdateDefinition<RateLimitDocument> CountOne(DateTime window, DateTime expiresAt) =>
        Builders<RateLimitDocument>.Update
            .Inc(c => c.Count, 1)
            .SetOnInsert(c => c.Window, window)
            .SetOnInsert(c => c.ExpiresAt, expiresAt);
}
