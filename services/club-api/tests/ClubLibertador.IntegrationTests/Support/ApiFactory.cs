using System.Net.Http.Headers;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>
/// The app against its own test database (dropped on dispose), with <see cref="TestAuthHandler"/> and a
/// <see cref="FakeTimeProvider"/> by default. Configure with <see cref="WithSetting"/> and <see cref="WithServices"/>
/// before the first request.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>
    /// The fake clock's start, in 2099: after the database server's clock, so TTL indexes (outbox, rate limits, credentials, pairing codes,
    /// claims) never remove a test's documents mid-test, as they did when tests stamped them with a past date (the TTL monitor runs every
    /// minute and deletes anything already expired by the server's clock).
    /// </summary>
    public static readonly DateTimeOffset StartTime = new(2099, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// How long a request waits for the shared rate limiter in tests: well above production's 2 s, so a loaded test machine doesn't turn
    /// fail-closed routes (billing, credentials, sensitive) into 503.
    /// </summary>
    public static readonly TimeSpan RateLimiterStoreTimeout = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, string?> _settings = new(StringComparer.Ordinal);
    private readonly List<Action<IServiceCollection>> _services = [];
    private string? _connectionString;
    private string _environment = "Testing";

    public ApiFactory()
        : this(MongoServer.NewDatabaseName())
    {
    }

    private ApiFactory(string databaseName)
    {
        DatabaseName = databaseName;
    }

    public string DatabaseName { get; }

    public FakeTimeProvider Time { get; } = new(StartTime);

    /// <summary>Stands in for the Auth0 Management API (no test calls Auth0); every operation succeeds unless a test says otherwise.</summary>
    public IAuth0ManagementClient Auth0 { get; } = CreateAuth0Stub();

    /// <summary>Stands in for Mercado Pago (no test calls it); see <see cref="StubMercadoPago"/>.</summary>
    internal InMemoryMercadoPago MercadoPago { get; } = new();

    /// <summary>Stands in for Cloudinary (no test calls it); see <see cref="StubImageStorage"/>.</summary>
    internal InMemoryImageStorage Images { get; } = new();

    /// <summary>Stands in for the push services (no test sends a real push); records every message.</summary>
    internal InMemoryPushServices Push { get; } = new();

    /// <summary>
    /// The VAPID pair outside Development, generated per test run (never committed); Development factories leave it unset so the local pair
    /// is generated and stored in <c>devVapidKeys</c>.
    /// </summary>
    internal static VapidKeyPair TestVapidKeys { get; } = VapidKeyPair.Generate();

    /// <summary>The webhook secret the app verifies <c>x-signature</c> with.</summary>
    public const string WebhookSecret = "test-webhook-secret";

    public const string AppPublicUrl = "http://localhost:5173";

    /// <summary>The QR token key outside Development (placeholder; the Development factories use the generated local key).</summary>
    public const string CredentialSigningKey = "test-credential-signing-key-placeholder-0123456789";

    /// <summary>
    /// The edge's origin secret outside Development, where the app refuses to start without one (placeholder); test clients send it like
    /// the edge does (<see cref="SendsOriginSecret"/>).
    /// </summary>
    public const string OriginSecret = "test-origin-secret-placeholder";

    /// <summary>Every log entry the app writes, for assertions on audit and warning logs.</summary>
    public LogCapture Logs { get; } = new();

    public IMongoDatabase Database => Services.GetRequiredService<IMongoDatabase>();

    protected virtual bool UseTestAuthentication => true;

    protected virtual bool UseFakeTime => true;

    /// <summary>Validates real tokens against <see cref="TestTokens"/> (when <see cref="UseTestAuthentication"/> is off).</summary>
    protected virtual bool UseTestSigningKey => !UseTestAuthentication;

    /// <summary>Replaces the identity admin with <see cref="Auth0"/>.</summary>
    protected virtual bool StubAuth0 => true;

    /// <summary>Replaces the Mercado Pago gateway with <see cref="MercadoPago"/>.</summary>
    protected virtual bool StubMercadoPago => true;

    /// <summary>Replaces the image storage with <see cref="Images"/>.</summary>
    protected virtual bool StubImageStorage => true;

    /// <summary>Test clients send <see cref="OriginSecret"/> as the edge would; off to test requests that bypass the edge.</summary>
    protected virtual bool SendsOriginSecret => true;

    /// <summary>A second app instance on an existing test database (for example to test state shared by replicas).</summary>
    public static ApiFactory SharingDatabase(string databaseName) => new(databaseName);

    /// <summary>Moves <see cref="Time"/> to the next whole millisecond (BSON precision) after a test advanced it by sub-millisecond ticks.</summary>
    public void AlignTimeToMilliseconds()
    {
        var remainder = Time.GetUtcNow().UtcTicks % TimeSpan.TicksPerMillisecond;
        if (remainder != 0)
        {
            Time.Advance(TimeSpan.FromTicks(TimeSpan.TicksPerMillisecond - remainder));
        }
    }

    public ApiFactory WithSetting(string key, string? value)
    {
        _settings[key] = value;
        return this;
    }

    /// <summary>The host environment (default <c>Testing</c>); <c>Development</c> also loads <c>appsettings.Development.json</c>.</summary>
    public ApiFactory WithEnvironment(string environment)
    {
        _environment = environment;
        return this;
    }

    public ApiFactory WithServices(Action<IServiceCollection> configure)
    {
        _services.Add(configure);
        return this;
    }

    public ApiFactory WithoutHostedService<THostedService>()
        where THostedService : IHostedService =>
        WithServices(services =>
        {
            var descriptor = services.Single(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(THostedService));
            services.Remove(descriptor);
        });

    /// <summary>A caller with <paramref name="subject"/> and a verified email derived from it.</summary>
    public HttpClient CreateClientAs(string subject) =>
        CreateClientAs(new TestIdentity(subject, $"{subject.Replace('|', '-')}@example.test"));

    public HttpClient CreateClientAs(TestIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var client = CreateClient();
        identity.Apply(client);
        return client;
    }

    public HttpClient CreateClientWithToken(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async ValueTask InitializeAsync() =>
        _connectionString ??= await MongoServer.ConnectionStringForAsync(DatabaseName);

    /// <summary>
    /// Test clients wait up to 10 minutes: a loaded machine can stretch a whole-seed request past HttpClient's default 100 s, which failed
    /// tests with a timeout instead of an assertion.
    /// </summary>
    protected override void ConfigureClient(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        base.ConfigureClient(client);
        client.Timeout = TimeSpan.FromMinutes(10);
        if (SendsOriginSecret)
        {
            client.DefaultRequestHeaders.Add(OriginSecretMiddleware.HeaderName, OriginSecret);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await MongoServer.DropAsync(DatabaseName);
        GC.SuppressFinalize(this);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment(_environment);
        builder.UseSetting("Mongo:ConnectionString", _connectionString ?? throw new InvalidOperationException("Call InitializeAsync first."));
        builder.UseSetting("Auth0:Domain", TestTokens.Domain);
        builder.UseSetting("Auth0:Audience", TestTokens.Audience);
        builder.UseSetting("Auth0:ManagementDomain", TestTokens.Domain);
        builder.UseSetting("Auth0Management:ClientId", "test-management-client");
        builder.UseSetting("Auth0Management:ClientSecret", "test-placeholder-not-a-secret");
        builder.UseSetting(OpenApiRegistration.EnabledKey, "true");
        builder.UseSetting("MercadoPago:AccessToken", "test-placeholder-not-a-token");
        builder.UseSetting("MercadoPago:WebhookSecret", WebhookSecret);
        builder.UseSetting("Media:CloudinaryUrl", "cloudinary://test-key:test-placeholder@test-cloud");
        builder.UseSetting("App:PublicUrl", AppPublicUrl);
        builder.UseSetting("Credentials:SigningKey", CredentialSigningKey);
        builder.UseSetting("Seed:OnStartup", "false");
        if (_environment != Environments.Development)
        {
            builder.UseSetting("Origin:SharedSecret", OriginSecret);
            builder.UseSetting("WebPush:PublicKey", TestVapidKeys.PublicKey);
            builder.UseSetting("WebPush:PrivateKey", TestVapidKeys.PrivateKey);
            builder.UseSetting("WebPush:Subject", "mailto:tests@example.com");
        }

        builder.UseSetting("RateLimiting:StoreTimeout", RateLimiterStoreTimeout.ToString("c", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            if (UseFakeTime)
            {
                services.AddSingleton<TimeProvider>(Time);
            }

            if (UseTestAuthentication)
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            }
            else if (UseTestSigningKey)
            {
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.UseLocalSigningKey);
            }

            if (StubAuth0)
            {
                services.AddSingleton(Auth0);
            }

            if (StubMercadoPago)
            {
                services.AddSingleton<IMercadoPagoGateway>(MercadoPago);
            }

            if (StubImageStorage)
            {
                services.AddSingleton<IImageStorage>(Images);
            }

            services.AddSingleton<IPushSender>(Push);
            services.AddSingleton<ILoggerProvider>(Logs);

            foreach (var configure in _services)
            {
                configure(services);
            }
        });
    }

    private static IAuth0ManagementClient CreateAuth0Stub()
    {
        var stub = Substitute.For<IAuth0ManagementClient>();
        stub.SendVerificationEmailAsync(default!, default).ReturnsForAnyArgs(true);
        stub.SetAdminAsync(default!, default, default).ReturnsForAnyArgs(true);
        stub.DeleteUserAsync(default!, default).ReturnsForAnyArgs(true);
        return stub;
    }
}

/// <summary>The real JWT bearer handler, validating against <see cref="TestTokens"/>, on the system clock.</summary>
public sealed class JwtApiFactory : ApiFactory
{
    protected override bool UseTestAuthentication => false;

    protected override bool UseFakeTime => false;
}

/// <summary>
/// The app in <c>Development</c> with the local substitutes (DEC-010): real JWT validation of the local identity provider's tokens, the real
/// dev identity admin, the fake Mercado Pago, the local image storage in its own directory (deleted on dispose), the system clock, and a high
/// <c>sensitive</c> rate limit so tests can sign in often.
/// </summary>
public class DevAuthApiFactory : ApiFactory
{
    public const string PublicUrl = "http://localhost:5173";
    public const string DemoPassword = "demo-password-1234";

    public DevAuthApiFactory()
    {
        LocalMediaRoot = Path.Combine(AppContext.BaseDirectory, "local-media", Guid.NewGuid().ToString("N"));
        WithEnvironment("Development")
            .WithSetting("Media:LocalRoot", LocalMediaRoot)
            .WithSetting("DevAuth:Enabled", "true")
            .WithSetting("DevAuth:DemoPassword", DemoPassword)
            .WithSetting("App:PublicUrl", PublicUrl)
            .WithSetting("Members:BootstrapAdminEmail", string.Empty)
            .WithSetting("RateLimiting:Policies:sensitive:PermitLimit", "1000")
            .WithServices(services => services.Configure<PasswordHasherOptions>(o => o.IterationCount = TestPasswordIterations));
    }

    /// <summary>
    /// PBKDF2 iterations for local accounts in tests (production code keeps ASP.NET Core's 100,000): every sign-up, sign-in and seed hashes
    /// passwords, and on a loaded machine the full cost made the local-substitute tests time out.
    /// </summary>
    public const int TestPasswordIterations = 1_000;

    protected override bool UseTestAuthentication => false;

    protected override bool UseFakeTime => false;

    protected override bool UseTestSigningKey => false;

    protected override bool StubAuth0 => false;

    protected override bool StubMercadoPago => false;

    protected override bool StubImageStorage => false;

    /// <summary>The local image storage's directory for this factory.</summary>
    public string LocalMediaRoot { get; }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(LocalMediaRoot))
        {
            Directory.Delete(LocalMediaRoot, recursive: true);
        }

        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// <see cref="DevAuthApiFactory"/> as after <c>dotnet run</c>: the seed runs at startup (<c>Seed:OnStartup</c>) with the Development
/// bootstrap admin, and the outbox runs in the background.
/// </summary>
public sealed class LocalStartupApiFactory : DevAuthApiFactory
{
    public LocalStartupApiFactory()
    {
        WithSetting("Seed:OnStartup", "true").WithSetting("Members:BootstrapAdminEmail", "admin@club.local");
    }
}
