using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Driver;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class MongoOptionsTests
{
    [Fact]
    public void Apply_SetsThePoolAndTimeoutsOnTheClient()
    {
        var options = new MongoOptions
        {
            ConnectionString = "mongodb://localhost:27017/club?serverSelectionTimeoutMS=30000",
            MaxConnectionPoolSize = 40,
            ServerSelectionTimeout = TimeSpan.FromSeconds(3),
        };
        var settings = MongoClientSettings.FromConnectionString(options.ConnectionString);

        options.Apply(settings);

        Assert.Equal(
            (40, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)),
            (settings.MaxConnectionPoolSize, settings.ServerSelectionTimeout, settings.ConnectTimeout, settings.WaitQueueTimeout));
    }

    [Fact]
    public void HasValidTimeouts_RejectsZero()
    {
        Assert.True(MongoOptions.HasValidTimeouts(new MongoOptions()));
        Assert.False(MongoOptions.HasValidTimeouts(new MongoOptions { ConnectTimeout = TimeSpan.Zero }));
    }
}
