using System.Net;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class HttpPipelineTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri UnknownRoute = new("/api/v1/anything", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UnknownRoute_Anonymous_Returns401EnvelopeWithSecurityHeaders()
    {
        var response = await factory.CreateClient().GetAsync(UnknownRoute, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        HttpAssert.HasSecurityHeaders(response);
    }

    [Fact]
    public async Task UnknownRoute_Authenticated_Returns404Envelope()
    {
        var response = await factory.CreateClientAs("auth0|member-1").GetAsync(UnknownRoute, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task CorrelationId_WellFormed_IsEchoed()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health/live");
        request.Headers.Add("X-Correlation-Id", "abc-12345-XYZ");

        var response = await factory.CreateClient().SendAsync(request, Ct);

        Assert.Equal("abc-12345-XYZ", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
    }

    [Fact]
    public async Task CorrelationId_Malformed_IsReplacedWithANewOne()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health/live");
        request.Headers.Add("X-Correlation-Id", "bad id<script>");

        var response = await factory.CreateClient().SendAsync(request, Ct);

        Assert.True(Guid.TryParse(Assert.Single(response.Headers.GetValues("X-Correlation-Id")), out _));
    }

    [Fact]
    public async Task Body_OverOneMegabyte_Returns413()
    {
        using var content = new ByteArrayContent(new byte[(1024 * 1024) + 1]);
        content.Headers.ContentType = new("application/json");

        var response = await factory.CreateClient().PostAsync(UnknownRoute, content, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, ErrorCodes.PayloadTooLarge);
    }

    [Fact]
    public async Task Body_NotJson_Returns415()
    {
        using var content = new StringContent("name=x", Encoding.UTF8, "application/x-www-form-urlencoded");

        var response = await factory.CreateClient().PostAsync(UnknownRoute, content, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.UnsupportedMediaType, ErrorCodes.UnsupportedMediaType);
    }

    [Fact]
    public async Task Body_Json_PassesTheGuard()
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        var response = await factory.CreateClient().PostAsync(UnknownRoute, content, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UnexpectedException_Returns500WithGenericEnvelopeAndHeaders()
    {
        await using var failing = new ApiFactory().WithServices(services =>
        {
            var limiter = Substitute.For<IRateLimiter>();
            limiter.TryAcquireAsync(default!, default!, default)
                .ReturnsForAnyArgs(Task.FromException<RateLimitDecision>(new InvalidOperationException("secret internal detail")));
            services.AddSingleton(limiter);
        });
        await failing.InitializeAsync();

        var response = await failing.CreateClient().GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        var body = await HttpAssert.ErrorAsync(response, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.DoesNotContain("secret", body.Errors[0].Description, StringComparison.OrdinalIgnoreCase);
        HttpAssert.HasSecurityHeaders(response);
    }
}
