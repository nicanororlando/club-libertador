using System.Net;
using System.Text;
using System.Text.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class Auth0ManagementClientTests : IDisposable
{
    private const string Domain = "login.custom.example.test";
    private const string ManagementDomain = "tenant.us.auth0.example.test";
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly Auth0ManagementTokenCache _tokens;

    public Auth0ManagementClientTests() => _tokens = new Auth0ManagementTokenCache(_time);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _tokens.Dispose();

    [Fact]
    public async Task SendVerificationEmail_Success_PostsTheJobWithAClientCredentialsToken()
    {
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.Created));

        Assert.True(await Client(stub).SendVerificationEmailAsync("auth0|abc", Ct));

        Assert.Equal(2, stub.Requests.Count);
        var token = stub.Requests[0];
        Assert.Equal((HttpMethod.Post, "/oauth/token"), (token.Method, token.Path));
        using var tokenBody = JsonDocument.Parse(token.Body!);
        Assert.Equal("client_credentials", tokenBody.RootElement.GetProperty("grant_type").GetString());
        Assert.Equal("mgmt-client", tokenBody.RootElement.GetProperty("client_id").GetString());
        Assert.Equal($"https://{ManagementDomain}/api/v2/", tokenBody.RootElement.GetProperty("audience").GetString());

        var job = stub.Requests[1];
        Assert.Equal((HttpMethod.Post, "/api/v2/jobs/verification-email"), (job.Method, job.Path));
        Assert.Equal("Bearer mgmt-token", job.Authorization);
        Assert.Contains("\"user_id\":\"auth0|abc\"", job.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_IsCachedUntilShortlyBeforeItExpires()
    {
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.OK));
        var client = Client(stub);

        await client.SetAdminAsync("auth0|a", true, Ct);
        await client.SetAdminAsync("auth0|a", true, Ct);
        _time.Advance(TimeSpan.FromSeconds(3600 - 60));
        await client.SetAdminAsync("auth0|a", true, Ct);

        Assert.Equal(2, stub.Requests.Count(r => r.Path == "/oauth/token"));
    }

    [Fact]
    public async Task SetAdmin_PatchesAppMetadataOfTheEscapedUser()
    {
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.OK));

        Assert.True(await Client(stub).SetAdminAsync("google-oauth2|12 3", true, Ct));

        var patch = stub.Requests[1];
        Assert.Equal(HttpMethod.Patch, patch.Method);
        Assert.Equal("/api/v2/users/google-oauth2%7C12%203", patch.RawPath);
        Assert.Equal("{\"app_metadata\":{\"admin\":true}}", patch.Body);
    }

    [Fact]
    public async Task DeleteUser_Success_ReturnsTrue()
    {
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.NoContent));

        Assert.True(await Client(stub).DeleteUserAsync("auth0|a", Ct));
        Assert.Equal(HttpMethod.Delete, stub.Requests[1].Method);
    }

    [Fact]
    public async Task Operation_UserNotFound_ReturnsFalse()
    {
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.NotFound));

        Assert.False(await Client(stub).SetAdminAsync("auth0|gone", false, Ct));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Operation_FailureStatus_Throws503IdentityUnavailable(HttpStatusCode status)
    {
        var stub = new StubHandler(request => Respond(request, status));

        var exception = await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => Client(stub).SendVerificationEmailAsync("auth0|a", Ct));

        Assert.Equal(Auth0ManagementRegistration.ErrorCode, exception.Code);
    }

    [Fact]
    public async Task Operation_Unauthorized_DropsTheCachedToken()
    {
        var calls = 0;
        var stub = new StubHandler(request => request.RequestUri!.AbsolutePath == "/oauth/token" || Interlocked.Increment(ref calls) > 1
            ? Respond(request, HttpStatusCode.OK)
            : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var client = Client(stub);

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => client.SetAdminAsync("auth0|a", true, Ct));
        Assert.True(await client.SetAdminAsync("auth0|a", true, Ct));

        Assert.Equal(2, stub.Requests.Count(r => r.Path == "/oauth/token"));
    }

    [Fact]
    public async Task Token_FailureStatus_Throws503()
    {
        var stub = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).DeleteUserAsync("auth0|a", Ct));
        Assert.Single(stub.Requests);
    }

    [Theory]
    [InlineData("<html>not json</html>")]
    [InlineData("{\"token_type\":\"Bearer\"}")]
    public async Task Token_MalformedBody_Throws503(string body)
    {
        var stub = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).SendVerificationEmailAsync("auth0|a", Ct));
    }

    [Fact]
    public async Task Operation_NetworkFailure_Throws503()
    {
        var stub = new StubHandler(_ => throw new HttpRequestException("connection refused"));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).SendVerificationEmailAsync("auth0|a", Ct));
    }

    [Fact]
    public async Task Operation_Timeout_Throws503()
    {
        var stub = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => Client(stub, TimeSpan.FromMilliseconds(100)).SendVerificationEmailAsync("auth0|a", Ct));
    }

    [Fact]
    public async Task Operation_CallerCancelled_IsNotMappedTo503()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.OK));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client(stub).SendVerificationEmailAsync("auth0|a", cancelled.Token));
    }

    [Fact]
    public async Task RegisteredClient_FailedPost_IsNotRetried()
    {
        var stub = new StubHandler(request => request.RequestUri!.AbsolutePath == "/oauth/token"
            ? Respond(request, HttpStatusCode.OK)
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await using var provider = RegisteredClientProvider(stub);

        var client = provider.GetRequiredService<IAuth0ManagementClient>();

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => client.SendVerificationEmailAsync("auth0|a", Ct));
        Assert.Single(stub.Requests, r => r.Path == "/api/v2/jobs/verification-email");
    }

    [Fact]
    public async Task RegisteredClient_CustomIssuerDomain_CallsTheManagementDomainWithItsAudience()
    {
        var stub = new StubHandler(request => Respond(request, HttpStatusCode.OK));
        await using var provider = RegisteredClientProvider(stub);

        Assert.True(await provider.GetRequiredService<IAuth0ManagementClient>().SetAdminAsync("auth0|a", true, Ct));

        Assert.All(stub.Requests, r => Assert.Equal(ManagementDomain, r.Host));
        using var tokenBody = JsonDocument.Parse(stub.Requests[0].Body!);
        Assert.Equal($"https://{ManagementDomain}/api/v2/", tokenBody.RootElement.GetProperty("audience").GetString());
    }

    private ServiceProvider RegisteredClientProvider(StubHandler stub)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth0:ManagementDomain"] = ManagementDomain,
            ["Auth0Management:ClientId"] = "mgmt-client",
            ["Auth0Management:ClientSecret"] = "placeholder",
        }).Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddHttpContextAccessor()
            .AddSingleton<TimeProvider>(_time)
            .AddTransient<CorrelationIdHandler>();
        services.AddOptions<Auth0Options>().Configure(o => o.Domain = Domain);
        services.AddClubAuth0Management(configuration);
        services.AddHttpClient(nameof(IAuth0ManagementClient)).ConfigurePrimaryHttpMessageHandler(() => stub);
        return services.BuildServiceProvider();
    }

    private Auth0ManagementClient Client(StubHandler stub, TimeSpan? timeout = null)
    {
        var http = new HttpClient(stub) { BaseAddress = new Uri($"https://{ManagementDomain}/"), Timeout = timeout ?? TimeSpan.FromSeconds(10) };
        return new Auth0ManagementClient(
            http,
            _tokens,
            Options.Create(new Auth0ManagementOptions { ManagementDomain = ManagementDomain, ClientId = "mgmt-client", ClientSecret = "placeholder" }),
            NullLogger<Auth0ManagementClient>.Instance);
    }

    private static HttpResponseMessage Respond(HttpRequestMessage request, HttpStatusCode status) =>
        request.RequestUri!.AbsolutePath == "/oauth/token"
            ? new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"access_token\":\"mgmt-token\",\"expires_in\":3600,\"token_type\":\"Bearer\"}", Encoding.UTF8, "application/json"),
            }
            : new HttpResponseMessage(status);

    internal sealed record RecordedRequest(HttpMethod Method, string Host, string Path, string RawPath, string? Authorization, string? Body);

    internal sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this((request, _) => Task.FromResult(respond(request)))
        {
        }

        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests)
            {
                Requests.Add(new RecordedRequest(
                    request.Method,
                    request.RequestUri!.Host,
                    request.RequestUri.AbsolutePath,
                    request.RequestUri.GetComponents(UriComponents.Path, UriFormat.UriEscaped).Insert(0, "/"),
                    request.Headers.Authorization?.ToString(),
                    body));
            }

            return await respond(request, cancellationToken);
        }
    }
}
