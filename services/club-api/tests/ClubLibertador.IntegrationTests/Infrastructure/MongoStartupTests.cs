using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class MigrationLog
{
    public List<string> Applied { get; } = [];
}

public sealed class RecordingMigration(string id, MigrationLog log) : IMigration
{
    public string Id => id;

    public async Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        log.Applied.Add(id);
        await database.GetCollection<BsonDocument>("migrationTarget").InsertOneAsync(new BsonDocument("by", id), cancellationToken: cancellationToken);
    }
}

public sealed class MigrationFactory : ApiFactory
{
    public MigrationFactory()
    {
        WithServices(services =>
        {
            services.AddSingleton(Log);
            services.AddSingleton<IMigration>(new RecordingMigration("test-002-backfill", Log));
            services.AddSingleton<IMigration>(new RecordingMigration("test-001-seed", Log));
        });
    }

    public MigrationLog Log { get; } = new();
}

public sealed class MongoStartupTests(MigrationFactory factory) : IClassFixture<MigrationFactory>
{
    private static readonly string[] ExpectedOrder = ["test-001-seed", "test-002-backfill"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("outbox", "publicId_unique")]
    [InlineData("outbox", "completedAt_occurredAt")]
    [InlineData("outbox", "completedAt_ttl")]
    [InlineData("rateLimits", "key_unique")]
    [InlineData("rateLimits", "expiresAt_ttl")]
    [InlineData("jobLocks", "name_unique")]
    [InlineData("migrations", "id_unique")]
    public async Task Startup_EnsuresInfrastructureIndexes(string collection, string index)
    {
        var indexes = await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct);

        Assert.Contains(indexes, i => i["name"].AsString == index);
    }

    [Fact]
    public async Task Startup_AppliesPendingMigrationsInIdOrderAndRecordsThem()
    {
        _ = factory.Server;

        Assert.Equal(ExpectedOrder, factory.Log.Applied);
        var records = await factory.Database.GetCollection<BsonDocument>("migrations")
            .Find(Builders<BsonDocument>.Filter.Regex("id", "^test-")).Sort(Builders<BsonDocument>.Sort.Ascending("id")).ToListAsync(Ct);
        Assert.Equal(ExpectedOrder, records.Select(r => r["id"].AsString));
        Assert.All(records, r => Assert.Equal(ApiFactory.StartTime.UtcDateTime, r["appliedAt"].ToUniversalTime()));
    }

    [Fact]
    public async Task RunAsync_AlreadyApplied_AppliesNothing()
    {
        _ = factory.Server;

        var applied = await factory.Services.GetRequiredService<MigrationRunner>().RunAsync(Ct);

        Assert.Equal(0, applied);
        Assert.Equal(2, factory.Log.Applied.Count);
    }
}
