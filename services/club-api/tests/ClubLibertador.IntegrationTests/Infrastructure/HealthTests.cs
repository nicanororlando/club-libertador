using System.Net;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.IntegrationTests.Support;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Health_MongoAnswers_Returns200WithStatusAndVersion()
    {
        var response = await factory.CreateClient().GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "status": "UP", "version": "local" }"""), await ReadJsonAsync(response)));
        HttpAssert.HasSecurityHeaders(response);
    }

    [Theory]
    [InlineData("/api/health/live")]
    [InlineData("/api/health/ready")]
    public async Task Probe_MongoAnswers_Returns200WithStatusOnly(string path)
    {
        var response = await factory.CreateClient().GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "status": "UP" }"""), await ReadJsonAsync(response)));
    }

    [Fact]
    public async Task Health_MongoDown_Returns503Down()
    {
        await using var down = await StartWithUnreachableMongoAsync();

        var response = await down.CreateClient().GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "status": "DOWN", "version": "local" }"""), await ReadJsonAsync(response)));
    }

    [Fact]
    public async Task Ready_MongoDown_Returns503Down_WhileLiveStaysUp()
    {
        await using var down = await StartWithUnreachableMongoAsync();
        var client = down.CreateClient();

        var ready = await client.GetAsync(new Uri("/api/health/ready", UriKind.Relative), Ct);
        var live = await client.GetAsync(new Uri("/api/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "status": "DOWN" }"""), await ReadJsonAsync(ready)));
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    private static async Task<ApiFactory> StartWithUnreachableMongoAsync()
    {
        var down = new ApiFactory()
            .WithSetting("Mongo:ConnectionString", "mongodb://127.0.0.1:1/club-libertador-test-unreachable?serverSelectionTimeoutMS=300&connectTimeoutMS=300")
            .WithoutHostedService<MongoStartupInitializer>()
            .WithoutHostedService<OutboxBackgroundService>();
        await down.InitializeAsync();
        return down;
    }

    private static async Task<JsonNode?> ReadJsonAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct));
}
