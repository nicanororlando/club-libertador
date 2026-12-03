using ClubLibertador.Api.Infrastructure.Health;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using MongoDB.Driver;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class BackgroundRulesTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 8)]
    [InlineData(8, 256)]
    [InlineData(9, 300)]
    [InlineData(20, 300)]
    public void OutboxBackoff_DoublesUpToFiveMinutes(int attempts, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), OutboxDispatcher.Backoff(attempts));

    [Fact]
    public void ValidateMigrations_OrdersById()
    {
        var ordered = MigrationRunner.Validate([new Migration("members-002-b"), new Migration("billing-001-a"), new Migration("members-001-a")]);

        Assert.Equal(["billing-001-a", "members-001-a", "members-002-b"], ordered.Select(m => m.Id));
    }

    [Theory]
    [InlineData("members-1-short")]
    [InlineData("Members-001-upper")]
    [InlineData("members_001_underscore")]
    [InlineData("001-members")]
    public void ValidateMigrations_MalformedId_Throws(string id) =>
        Assert.Throws<InvalidOperationException>(() => MigrationRunner.Validate([new Migration(id)]));

    [Fact]
    public void ValidateMigrations_DuplicateId_Throws() =>
        Assert.Throws<InvalidOperationException>(() => MigrationRunner.Validate([new Migration("members-001-a"), new Migration("members-001-a")]));

    [Fact]
    public void AppVersion_WithoutSourceRevision_IsLocal() => Assert.Equal("local", AppVersion.Current);

    private sealed class Migration(string id) : IMigration
    {
        public string Id => id;

        public Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
