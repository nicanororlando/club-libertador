using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;

namespace ClubLibertador.IntegrationTests.Support;

public static class HttpAssert
{
    public static async Task<ApiErrorResponse> ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        ArgumentNullException.ThrowIfNull(response);
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(body);
        var error = Assert.Single(body.Errors);
        Assert.Equal(code, error.Code);
        return body;
    }

    public static void HasSecurityHeaders(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var headers = response.Headers;
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Single(response, "X-Frame-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Single(response, "Referrer-Policy"));
        Assert.Equal("same-origin", Single(response, "Cross-Origin-Opener-Policy"));
        Assert.Equal("camera=(), microphone=(), geolocation=()", Single(response, "Permissions-Policy"));
        Assert.StartsWith("default-src 'none'", Single(response, "Content-Security-Policy"), StringComparison.Ordinal);
        Assert.Equal("max-age=31536000; includeSubDomains", Single(response, "Strict-Transport-Security"));
        Assert.True(headers.CacheControl?.NoStore, "Cache-Control: no-store");
        Assert.False(headers.Contains("Server"));
        Assert.True(headers.Contains("X-Correlation-Id"));
    }

    private static string Single(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values)
            ? Assert.Single(values)
            : throw new Xunit.Sdk.XunitException($"Missing header {name}");
}
