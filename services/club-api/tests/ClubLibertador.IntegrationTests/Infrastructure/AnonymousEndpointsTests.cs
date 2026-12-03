using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ClubLibertador.IntegrationTests.Infrastructure;

/// <summary>Every anonymous endpoint is listed in <see cref="AnonymousEndpoints"/>, and every entry exists.</summary>
public sealed class AnonymousEndpointsTests(ApiFactory factory)
    : AnonymousEndpointsTestsBase(factory, AnonymousEndpoints.All), IClassFixture<ApiFactory>;

/// <summary>The app's anonymous endpoints are exactly <paramref name="expected"/>, each with its listed rate-limit policy.</summary>
public abstract class AnonymousEndpointsTestsBase(ApiFactory factory, IReadOnlyList<AnonymousEndpoint> expected)
{
    [Fact]
    public void AnonymousEndpoints_MatchTheRegisteredList()
    {
        var anonymous = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .SelectMany(e => Methods(e).Select(method => $"{method} {Pattern(e)}"))
            .Order(StringComparer.Ordinal);

        var listed = expected.Select(a => $"{a.Method} {a.Pattern}").Order(StringComparer.Ordinal);

        Assert.Equal(listed, anonymous);
    }

    [Fact]
    public void AnonymousEndpoints_UseTheirListedRateLimitPolicy()
    {
        foreach (var entry in expected)
        {
            var endpoint = Assert.Single(Endpoints(), e => Pattern(e) == entry.Pattern && Methods(e).Contains(entry.Method));
            Assert.Equal(entry.RateLimitPolicy, endpoint.Metadata.GetMetadata<RateLimitMetadata>()?.Policy);
            Assert.False(string.IsNullOrWhiteSpace(entry.Reason));
        }
    }

    private List<RouteEndpoint> Endpoints()
    {
        _ = factory.Server;
        return [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];
    }

    private static string Pattern(RouteEndpoint endpoint)
    {
        var raw = endpoint.RoutePattern.RawText ?? string.Empty;
        return raw.StartsWith('/') ? raw : "/" + raw;
    }

    private static IEnumerable<string> Methods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"];
}
