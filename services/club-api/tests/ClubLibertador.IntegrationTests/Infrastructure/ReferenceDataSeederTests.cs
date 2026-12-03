using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class SampleReference : IReferenceDocument
{
    public ObjectId Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = [];

    public bool Active { get; set; }

    public DateTime UpdatedAt { get; set; }
}

public sealed class ReferenceDataSeederTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ReferenceDataSeeder<SampleReference> Seeder => factory.Services.GetRequiredService<ReferenceDataSeeder<SampleReference>>();

    [Fact]
    public async Task Seed_InsertsThenIsIdempotent()
    {
        var collection = NewCollection();

        var first = await Seeder.SeedAsync(collection, [Item("A", "Uno"), Item("B", "Dos")], Ct);
        factory.Time.Advance(TimeSpan.FromMinutes(1));
        var second = await Seeder.SeedAsync(collection, [Item("A", "Uno"), Item("B", "Dos")], Ct);

        Assert.Equal(new SeedResult(2, 0), first);
        Assert.Equal(new SeedResult(0, 0), second);
        var stored = await ReadAsync(collection);
        Assert.Equal(2, stored.Count);
        Assert.All(stored, d => Assert.True(d.Active));
        Assert.All(stored, d => Assert.Equal(ApiFactory.StartTime.UtcDateTime, d.UpdatedAt));
    }

    [Fact]
    public async Task Seed_ChangedItemIsUpdated_RemovedItemIsDeactivatedNotDeleted_ReaddedIsReactivated()
    {
        var collection = NewCollection();
        await Seeder.SeedAsync(collection, [Item("A", "Uno", "x"), Item("B", "Dos")], Ct);

        var changed = await Seeder.SeedAsync(collection, [Item("A", "Uno bis", "x", "y")], Ct);
        var afterRemoval = (await ReadAsync(collection)).ToDictionary(d => d.Code);
        var readded = await Seeder.SeedAsync(collection, [Item("A", "Uno bis", "x", "y"), Item("B", "Dos")], Ct);

        Assert.Equal(new SeedResult(1, 1), changed);
        Assert.Equal("Uno bis", afterRemoval["A"].Label);
        Assert.Equal(["x", "y"], afterRemoval["A"].Tags);
        Assert.False(afterRemoval["B"].Active);
        Assert.Equal(new SeedResult(1, 0), readded);
        Assert.True((await ReadAsync(collection)).Single(d => d.Code == "B").Active);
    }

    [Fact]
    public async Task Seed_LockHeldByAnotherInstance_Skips()
    {
        var collection = NewCollection();
        await factory.Database.GetCollection<BsonDocument>("jobLocks").InsertOneAsync(
            new BsonDocument
            {
                ["name"] = $"seed-{collection}",
                ["owner"] = "another-instance",
                ["lockedUntil"] = factory.Time.GetUtcNow().AddMinutes(1).UtcDateTime,
            },
            cancellationToken: Ct);

        var result = await Seeder.SeedAsync(collection, [Item("A", "Uno")], Ct);

        Assert.True(result.Skipped);
        Assert.Empty(await ReadAsync(collection));
    }

    [Fact]
    public async Task Seed_DuplicateCodes_Throws() =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Seeder.SeedAsync(NewCollection(), [Item("A", "Uno"), Item("A", "Otro")], Ct));

    private static string NewCollection() => $"reference{Guid.NewGuid():N}";

    private static SampleReference Item(string code, string label, params string[] tags) =>
        new() { Code = code, Label = label, Tags = [.. tags] };

    private Task<List<SampleReference>> ReadAsync(string collection) =>
        factory.Database.GetCollection<SampleReference>(collection).Find(FilterDefinition<SampleReference>.Empty).ToListAsync(Ct);
}
