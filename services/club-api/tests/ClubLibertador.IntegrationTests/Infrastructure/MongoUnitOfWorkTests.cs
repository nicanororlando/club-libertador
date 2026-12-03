using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class MongoUnitOfWorkTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IMongoUnitOfWork UnitOfWork => factory.Services.GetRequiredService<IMongoUnitOfWork>();

    [Fact]
    public void Client_UsesTheBoundedPoolAndTimeouts()
    {
        var settings = factory.Services.GetRequiredService<IMongoClient>().Settings;

        Assert.Equal(
            (100, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)),
            (settings.MaxConnectionPoolSize, settings.ServerSelectionTimeout, settings.ConnectTimeout, settings.WaitQueueTimeout));
    }

    [Fact]
    public async Task RunAsync_Success_CommitsTheWork()
    {
        var collection = Collection();

        await UnitOfWork.RunAsync(session => collection.InsertOneAsync(session, new BsonDocument("n", 1), cancellationToken: Ct), Ct);

        Assert.Equal(1, await collection.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
    }

    [Fact]
    public async Task RunAsync_TransientErrorTwice_RetriesAndCommitsOnce()
    {
        var collection = Collection();
        var attempts = 0;

        await UnitOfWork.RunAsync(
            async session =>
            {
                attempts++;
                await collection.InsertOneAsync(session, new BsonDocument("attempt", attempts), cancellationToken: Ct);
                if (attempts < 3)
                {
                    throw Transient();
                }
            },
            Ct);

        Assert.Equal(3, attempts);
        var stored = await collection.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(Ct);
        Assert.Equal(3, Assert.Single(stored)["attempt"].AsInt32);
    }

    [Fact]
    public async Task RunAsync_TransientErrorOnEveryAttempt_BacksOffThenGivesUpWith503AndRollsBack()
    {
        var collection = Collection();
        var attempts = 0;
        var delays = new List<TimeSpan>();
        var unitOfWork = new MongoUnitOfWork(
            factory.Services.GetRequiredService<IMongoClient>(),
            NullLogger<MongoUnitOfWork>.Instance,
            (wait, _) =>
            {
                delays.Add(wait);
                return Task.CompletedTask;
            });

        var exception = await Assert.ThrowsAsync<DependencyUnavailableException>(() => unitOfWork.RunAsync(
            async session =>
            {
                attempts++;
                await collection.InsertOneAsync(session, new BsonDocument("attempt", attempts), cancellationToken: Ct);
                throw Transient();
            },
            Ct));

        Assert.Equal(MongoUnitOfWork.BusyCode, exception.Code);
        Assert.IsType<MongoException>(exception.InnerException);
        Assert.Equal(MongoUnitOfWork.MaxAttempts, attempts);
        Assert.Equal(MongoUnitOfWork.MaxAttempts - 1, delays.Count);
        Assert.All(delays, wait => Assert.InRange(wait, TimeSpan.FromMilliseconds(10), MongoUnitOfWork.MaxBackoff));
        Assert.Equal(0, await collection.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
    }

    [Fact]
    public async Task RunAsync_RealWriteConflicts_AllCommitAfterRetries()
    {
        var collection = Collection();
        await collection.InsertOneAsync(new BsonDocument { ["_id"] = "hot", ["n"] = 0 }, cancellationToken: Ct);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => UnitOfWork.RunAsync(
            session => collection.UpdateOneAsync(
                session, Builders<BsonDocument>.Filter.Eq("_id", "hot"), Builders<BsonDocument>.Update.Inc("n", 1), cancellationToken: Ct),
            Ct)));

        Assert.Equal(5, (await collection.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct))["n"].AsInt32);
    }

    [Fact]
    public async Task RunAsync_OtherError_RollsBackWithoutRetry()
    {
        var collection = Collection();
        var attempts = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => UnitOfWork.RunAsync(
            async session =>
            {
                attempts++;
                await collection.InsertOneAsync(session, new BsonDocument("n", 1), cancellationToken: Ct);
                throw new InvalidOperationException("business rule");
            },
            Ct));

        Assert.Equal(1, attempts);
        Assert.Equal(0, await collection.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
    }

    private IMongoCollection<BsonDocument> Collection()
    {
        var name = $"uow{Guid.NewGuid():N}";
        factory.Database.CreateCollection(name, cancellationToken: Ct);
        return factory.Database.GetCollection<BsonDocument>(name);
    }

    private static MongoException Transient()
    {
        var exception = new MongoException("simulated write conflict");
        exception.AddErrorLabel("TransientTransactionError");
        return exception;
    }
}
