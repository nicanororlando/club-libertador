using System.Net;
using ClubLibertador.Api.Common;
using ClubLibertador.IntegrationTests.Support;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class OriginSecretFactory : ApiFactory
{
    public const string Current = "current-origin-secret";
    public const string Previous = "previous-origin-secret";

    public OriginSecretFactory()
    {
        WithSetting("Origin:SharedSecret", Current);
        WithSetting("Origin:SharedSecretPrevious", Previous);
    }

    protected override bool SendsOriginSecret => false;
}

public sealed class OriginSecretTests(OriginSecretFactory factory) : IClassFixture<OriginSecretFactory>
{
    private static readonly Uri Health = new("/api/health", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-secret")]
    [InlineData("current-origin-secre")]
    public async Task Request_WithoutTheSecret_Returns403(string? secret)
    {
        var response = await SendAsync(Health, secret);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, ErrorCodes.OriginForbidden);
        HttpAssert.HasSecurityHeaders(response);
    }

    [Theory]
    [InlineData(OriginSecretFactory.Current)]
    [InlineData(OriginSecretFactory.Previous)]
    public async Task Request_WithCurrentOrPreviousSecret_IsServed(string secret)
    {
        var response = await SendAsync(Health, secret);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/health/live")]
    [InlineData("/api/health/ready")]
    public async Task PlatformProbe_WithoutTheSecret_IsServed(string path)
    {
        var response = await SendAsync(new Uri(path, UriKind.Relative), secret: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedRoute_WithoutTheSecret_Returns403BeforeAuthentication()
    {
        var response = await SendAsync(new Uri("/api/v1/anything", UriKind.Relative), secret: null);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, ErrorCodes.OriginForbidden);
    }

    private async Task<HttpResponseMessage> SendAsync(Uri path, string? secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (secret is not null)
        {
            request.Headers.Add("X-Origin-Secret", secret);
        }

        return await factory.CreateClient().SendAsync(request, Ct);
    }
}
