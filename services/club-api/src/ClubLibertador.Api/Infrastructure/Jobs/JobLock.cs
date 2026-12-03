using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Jobs;

/// <summary>A lease lock in <c>jobLocks</c> so that one instance at a time runs a scheduled job.</summary>
public interface IJobLock
{
    /// <summary>This instance's owner id.</summary>
    string Owner { get; }

    /// <summary>Takes or renews the lock for <paramref name="lease"/>; false when another owner holds an unexpired lease.</summary>
    Task<bool> TryAcquireAsync(string name, TimeSpan lease, CancellationToken cancellationToken);

    Task ReleaseAsync(string name, CancellationToken cancellationToken);
}

internal sealed class JobLockDocument
{
    public ObjectId Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Owner { get; set; } = string.Empty;

    public DateTime LockedUntil { get; set; }
}

internal sealed class MongoJobLock(IMongoDatabase database, TimeProvider timeProvider) : IJobLock
{
    private const int DuplicateKey = 11000;

    private readonly IMongoCollection<JobLockDocument> _locks =
        database.GetCollection<JobLockDocument>(InfrastructureCollections.JobLocks);

    public string Owner { get; } = Guid.NewGuid().ToString("N");

    public async Task<bool> TryAcquireAsync(string name, TimeSpan lease, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var filter = Builders<JobLockDocument>.Filter.Eq(l => l.Name, name)
            & (Builders<JobLockDocument>.Filter.Lte(l => l.LockedUntil, now) | Builders<JobLockDocument>.Filter.Eq(l => l.Owner, Owner));
        var update = Builders<JobLockDocument>.Update
            .Set(l => l.Owner, Owner)
            .Set(l => l.LockedUntil, now + lease);

        try
        {
            await _locks.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Code == DuplicateKey)
        {
            return false;
        }
    }

    public Task ReleaseAsync(string name, CancellationToken cancellationToken)
    {
        var filter = Builders<JobLockDocument>.Filter.Eq(l => l.Name, name) & Builders<JobLockDocument>.Filter.Eq(l => l.Owner, Owner);
        var update = Builders<JobLockDocument>.Update.Set(l => l.LockedUntil, timeProvider.GetUtcNow().UtcDateTime);
        return _locks.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
    }
}

public static class JobsRegistration
{
    public static IServiceCollection AddClubJobs(this IServiceCollection services)
    {
        services.AddSingleton<IJobLock, MongoJobLock>();
        return services;
    }
}
