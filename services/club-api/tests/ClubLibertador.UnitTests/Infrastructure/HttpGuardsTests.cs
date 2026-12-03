using System.Net;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class HttpGuardsTests
{
    [Theory]
    [InlineData("application/json", true)]
    [InlineData("application/json; charset=utf-8", true)]
    [InlineData("application/merge-patch+json", true)]
    [InlineData("text/plain", false)]
    [InlineData("multipart/form-data; boundary=x", false)]
    [InlineData(null, false)]
    public void IsJson_AcceptsJsonMediaTypesOnly(string? contentType, bool expected) =>
        Assert.Equal(expected, RequestGuardMiddleware.IsJson(contentType));

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void SecurityHeaders_HstsOnlyOutsideDevelopment(bool includeHsts, bool expected)
    {
        IHeaderDictionary headers = new HeaderDictionary { ["Server"] = "Kestrel" };

        SecurityHeadersMiddleware.Apply(headers, includeHsts);

        Assert.Equal(expected, headers.ContainsKey("Strict-Transport-Security"));
        Assert.Equal("no-store", headers.CacheControl.ToString());
        Assert.False(headers.ContainsKey("Server"));
    }

    [Fact]
    public void ClientIp_EdgeHeaderWithoutVerifiedOrigin_IsIgnored()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers[ClientIp.EdgeHeader] = "203.0.113.7";

        Assert.Equal("10.0.0.1", ClientIp.Resolve(context));
    }

    [Fact]
    public void ClientIp_EdgeHeaderWithVerifiedOrigin_IsUsed()
    {
        var context = new DefaultHttpContext();
        context.Items[OriginSecretMiddleware.VerifiedItemKey] = true;
        context.Request.Headers[ClientIp.EdgeHeader] = "203.0.113.7";

        Assert.Equal("203.0.113.7", ClientIp.Resolve(context));
    }

    [Fact]
    public void ClientIp_NoAddress_IsUnknown() => Assert.Equal("unknown", ClientIp.Resolve(new DefaultHttpContext()));

    [Theory]
    [InlineData("/api/v1/things", null, RateLimitPolicies.Default)]
    [InlineData("/openapi/v1.json", null, RateLimitPolicies.None)]
    [InlineData("/api/v1/webhooks", RateLimitPolicies.Sensitive, RateLimitPolicies.Sensitive)]
    public void ResolvePolicy_UsesEndpointMetadataOrDefaultForApi(string path, string? metadata, string expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (metadata is not null)
        {
            context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new RateLimitMetadata(metadata)), "test"));
        }

        Assert.Equal(expected, RateLimitingMiddleware.ResolvePolicy(context));
    }
}
