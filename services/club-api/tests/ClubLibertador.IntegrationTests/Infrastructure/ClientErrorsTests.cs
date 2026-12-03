using System.Net;
using System.Net.Http.Json;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class ClientErrorsFactory : ApiFactory
{
    public ClientErrorsFactory() => WithSetting("RateLimiting:Policies:client-errors:PermitLimit", "3");
}

public sealed class ClientErrorsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri Route = new(ClientErrorsEndpoints.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Report_Anonymous_Returns202AndLogsWithoutQueryOrFragment()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = JsonContent.Create(new { message = "TypeError: x is undefined", path = "/promociones/7?token=secret#top", release = "abc123" }),
        };
        request.Headers.Add("X-Correlation-Id", "client-error-0001");

        var response = await factory.CreateClient().SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var entry = Assert.Single(factory.Logs.InCategory(ClientErrorsEndpoints.LogCategory), e => Equals(e.State["Release"], "abc123"));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("/promociones/7", entry.State["ClientPath"]);
        Assert.Equal("client-error-0001", entry.State["CorrelationId"]);
        Assert.DoesNotContain("secret", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Report_MissingMessage_Returns400InvalidField()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(Route, new { path = "/" }, Ct);

        var body = await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal("message", body.Errors[0].Field);
    }

    [Fact]
    public async Task Report_BodyOver4Kilobytes_Returns413()
    {
        using var content = new StringContent(
            $"{{\"message\":\"x\",\"stack\":\"{new string('s', 4200)}\"}}", Encoding.UTF8, "application/json");

        var response = await factory.CreateClient().PostAsync(Route, content, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, ErrorCodes.PayloadTooLarge);
    }
}

public sealed class ClientErrorsFloodTests(ClientErrorsFactory factory) : IClassFixture<ClientErrorsFactory>
{
    private static readonly Uri Route = new(ClientErrorsEndpoints.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Report_Flood_Returns429()
    {
        var client = factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Route, new { message = "x" }, Ct)).StatusCode);
        }

        var limited = await client.PostAsJsonAsync(Route, new { message = "x" }, Ct);

        await HttpAssert.ErrorAsync(limited, HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

}

public sealed class RateLimiterOutageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LimiterUnavailable_FailClosedRouteReturns503_DefaultRouteStillServes()
    {
        await using var factory = new ApiFactory().WithServices(services =>
        {
            var limiter = Substitute.For<IRateLimiter>();
            limiter.TryAcquireAsync(default!, default!, default).ThrowsAsyncForAnyArgs(new TimeoutException("store down"));
            services.AddSingleton(limiter);
        });
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        var closed = await client.PostAsJsonAsync(new Uri(ClientErrorsEndpoints.Path, UriKind.Relative), new { message = "x" }, Ct);
        var open = await client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        await HttpAssert.ErrorAsync(closed, HttpStatusCode.ServiceUnavailable, ErrorCodes.DependencyUnavailable);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
    }
}
