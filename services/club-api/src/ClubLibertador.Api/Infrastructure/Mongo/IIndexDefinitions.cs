using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

/// <summary>The indexes of one module (or of the shared infrastructure); ensured at startup, idempotent.</summary>
public interface IIndexDefinitions
{
    Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken);
}

/// <summary>
/// A versioned, expand-only data migration, applied once under a job lock and recorded in <c>migrations</c>.
/// <see cref="Id"/> is <c>{module}-{nnn}-{name}</c>; migrations run in ordinal order of their ids.
/// </summary>
public interface IMigration
{
    string Id { get; }

    Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken);
}
