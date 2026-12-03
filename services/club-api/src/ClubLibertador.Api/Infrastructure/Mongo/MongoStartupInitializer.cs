using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

/// <summary>Reference data a module upserts at startup with <see cref="ReferenceDataSeeder{TDocument}"/>.</summary>
public interface IStartupSeed
{
    Task SeedAsync(CancellationToken cancellationToken);
}

/// <summary>Ensures every module's indexes, applies pending migrations, then seeds reference data, before the app serves requests.</summary>
internal sealed class MongoStartupInitializer(
    IMongoDatabase database,
    IEnumerable<IIndexDefinitions> indexDefinitions,
    MigrationRunner migrationRunner,
    IEnumerable<IStartupSeed> seeds) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var definitions in indexDefinitions)
        {
            await definitions.EnsureAsync(database, cancellationToken);
        }

        await migrationRunner.RunAsync(cancellationToken);

        foreach (var seed in seeds)
        {
            await seed.SeedAsync(cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
