using System.Net;
using System.Text;
using System.Text.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClubLibertador.UnitTests.Modules.Billing;

public sealed class MercadoPagoClientTests
{
    private const string PreapprovalJson =
        "{\"id\":\"2c938084\",\"status\":\"authorized\",\"external_reference\":\"checkout-1\",\"init_point\":\"https://mp.example/checkout\"," +
        "\"next_payment_date\":\"2026-02-01T12:00:00.000-03:00\",\"auto_recurring\":{\"transaction_amount\":5900.0,\"start_date\":\"2026-01-01T12:00:00.000-03:00\"}}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_PostsThePreapprovalWithTheIdempotencyKeyAndToken()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.Created, PreapprovalJson.Replace("authorized", "pending", StringComparison.Ordinal)));
        var start = new DateTimeOffset(2026, 3, 1, 15, 0, 0, TimeSpan.Zero);

        var created = await Client(stub).CreatePreapprovalAsync(
            new PreapprovalRequest("checkout-1", "Club Libertador – Customer", "ana@example.test", "http://localhost:5173/membresia?checkout=checkout-1", 5900, start),
            "checkout-1",
            Ct);

        Assert.Equal(("2c938084", PreapprovalStatus.Pending, "https://mp.example/checkout", 5900), (created.Id, created.Status, created.InitPoint, created.AmountArs));
        var request = Assert.Single(stub.Requests);
        Assert.Equal((HttpMethod.Post, "/preapproval"), (request.Method, request.Path));
        Assert.Equal("checkout-1", request.IdempotencyKey);
        Assert.Equal("Bearer test-token", request.Authorization);
        using var body = JsonDocument.Parse(request.Body!);
        var root = body.RootElement;
        Assert.Equal(
            ("checkout-1", "ana@example.test", "pending"),
            (root.GetProperty("external_reference").GetString(), root.GetProperty("payer_email").GetString(), root.GetProperty("status").GetString()));
        var recurring = root.GetProperty("auto_recurring");
        Assert.Equal((1, "months", 5900, "ARS", "2026-03-01T15:00:00.000Z"), (
            recurring.GetProperty("frequency").GetInt32(),
            recurring.GetProperty("frequency_type").GetString(),
            recurring.GetProperty("transaction_amount").GetInt32(),
            recurring.GetProperty("currency_id").GetString(),
            recurring.GetProperty("start_date").GetString()));
    }

    [Fact]
    public async Task Get_MapsThePreapproval()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, PreapprovalJson));

        var found = await Client(stub).GetPreapprovalAsync("2c938084", Ct);

        Assert.NotNull(found);
        Assert.Equal((PreapprovalStatus.Authorized, "checkout-1"), (found.Status, found.ExternalReference));
        Assert.Equal(new DateTimeOffset(2026, 2, 1, 15, 0, 0, TimeSpan.Zero), found.NextPaymentDate);
        Assert.Equal((HttpMethod.Get, "/preapproval/2c938084"), (stub.Requests[0].Method, stub.Requests[0].Path));
    }

    [Fact]
    public async Task Get_NotFound_ReturnsNull()
    {
        var stub = new Stub(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await Client(stub).GetPreapprovalAsync("missing", Ct));
        Assert.Null(await Client(stub).GetAuthorizedPaymentAsync("missing", Ct));
    }

    [Fact]
    public async Task Find_SearchesByExternalReference()
    {
        var stub = new Stub(request => request.RequestUri!.Query.Contains("none", StringComparison.Ordinal)
            ? Json(HttpStatusCode.OK, "{\"results\":[]}")
            : Json(HttpStatusCode.OK, $"{{\"results\":[{PreapprovalJson}]}}"));
        var client = Client(stub);

        Assert.Equal("2c938084", (await client.FindPreapprovalAsync("checkout-1", Ct))?.Id);
        Assert.Null(await client.FindPreapprovalAsync("none", Ct));
        Assert.Equal("/preapproval/search", stub.Requests[0].Path);
        Assert.Equal("?external_reference=checkout-1&limit=1", stub.Requests[0].Query);
    }

    [Theory]
    [InlineData(PreapprovalStatus.Paused, "paused")]
    [InlineData(PreapprovalStatus.Authorized, "authorized")]
    [InlineData(PreapprovalStatus.Cancelled, "cancelled")]
    public async Task UpdateStatus_PutsTheStatus(PreapprovalStatus status, string expected)
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, PreapprovalJson));

        await Client(stub).UpdatePreapprovalStatusAsync("2c938084", status, Ct);

        Assert.Equal(
            (HttpMethod.Put, "/preapproval/2c938084", $"{{\"status\":\"{expected}\"}}"),
            (stub.Requests[0].Method, stub.Requests[0].Path, stub.Requests[0].Body));
    }

    [Fact]
    public async Task UpdateStatus_UnknownPreapproval_Throws503()
    {
        var stub = new Stub(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).UpdatePreapprovalStatusAsync("x", PreapprovalStatus.Paused, Ct));
    }

    [Theory]
    [InlineData("approved", AuthorizedPaymentStatus.Approved)]
    [InlineData("rejected", AuthorizedPaymentStatus.Rejected)]
    [InlineData("refunded", AuthorizedPaymentStatus.Refunded)]
    [InlineData("in_process", AuthorizedPaymentStatus.Pending)]
    public async Task AuthorizedPayment_MapsThePaymentStatus(string status, AuthorizedPaymentStatus expected)
    {
        var stub = new Stub(_ => Json(
            HttpStatusCode.OK,
            "{\"id\":6114264375,\"preapproval_id\":\"2c938084\",\"transaction_amount\":9900,\"debit_date\":\"2026-02-01T10:00:00.000-03:00\","
            + $"\"payment\":{{\"id\":1,\"status\":\"{status}\"}}}}"));

        var payment = await Client(stub).GetAuthorizedPaymentAsync("6114264375", Ct);

        Assert.Equal(("6114264375", "2c938084", 9900, expected), (payment!.Id, payment.PreapprovalId, payment.AmountArs, payment.Status));
        Assert.Equal(new DateTimeOffset(2026, 2, 1, 13, 0, 0, TimeSpan.Zero), payment.Date);
        Assert.Equal("/authorized_payments/6114264375", stub.Requests[0].Path);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, null)]
    [InlineData(HttpStatusCode.BadRequest, null)]
    [InlineData(HttpStatusCode.OK, "<html>not json</html>")]
    [InlineData(HttpStatusCode.OK, "{\"id\":\"x\",\"status\":\"weird\"}")]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"pending\"}")]
    public async Task Failures_AndMalformedBodies_Throw503PaymentsUnavailable(HttpStatusCode status, string? body)
    {
        var stub = new Stub(_ => body is null ? new HttpResponseMessage(status) : Json(status, body));

        var exception = await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).GetPreapprovalAsync("x", Ct));

        Assert.Equal(MercadoPagoRegistration.ErrorCode, exception.Code);
    }

    [Fact]
    public async Task AuthorizedPayment_WithoutIds_Throws503()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, "{\"transaction_amount\":1}"));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).GetAuthorizedPaymentAsync("x", Ct));
    }

    [Fact]
    public async Task NetworkFailure_Throws503()
    {
        var stub = new Stub(_ => throw new HttpRequestException("connection refused"));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub).GetPreapprovalAsync("x", Ct));
    }

    [Fact]
    public async Task Timeout_Throws503()
    {
        var stub = new Stub(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Client(stub, TimeSpan.FromMilliseconds(100)).GetPreapprovalAsync("x", Ct));
    }

    [Fact]
    public async Task RegisteredClient_FailedPost_IsNotRetried()
    {
        var stub = new Stub(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await using var provider = RegisteredProvider(stub);
        var client = provider.GetRequiredService<IMercadoPagoGateway>();

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => client.CreatePreapprovalAsync(
            new PreapprovalRequest("c", "r", "a@example.test", "http://localhost/back", 1, DateTimeOffset.UnixEpoch), "c", Ct));

        var request = Assert.Single(stub.Requests);
        Assert.Equal("api.mercadopago.com", request.Host);
    }

    [Theory]
    [InlineData("Live", "token", "secret", true)]
    [InlineData("live", "token", "secret", true)]
    [InlineData("Live", null, "secret", false)]
    [InlineData("Live", "token", null, false)]
    [InlineData("Fake", null, null, true)]
    [InlineData("Sandbox", "token", "secret", false)]
    public void Options_LiveNeedsTheSecrets(string mode, string? token, string? secret, bool valid) =>
        Assert.Equal(valid, MercadoPagoOptions.IsValid(new MercadoPagoOptions { Mode = mode, AccessToken = token, WebhookSecret = secret }));

    [Fact]
    public void Options_ReadTheDeploymentVariables()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MERCADOPAGO_ACCESS_TOKEN"] = "from-env",
            ["MERCADOPAGO_WEBHOOK_SECRET"] = "secret-env",
        }).Build();
        var options = new MercadoPagoOptions();

        MercadoPagoOptions.Configure(options, configuration);

        Assert.Equal(("Live", "from-env", "secret-env", false), (options.Mode, options.AccessToken, options.WebhookSecret, options.IsFake));
    }

    private static ServiceProvider RegisteredProvider(Stub stub)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MercadoPago:AccessToken"] = "test-token",
            ["MercadoPago:WebhookSecret"] = "secret",
        }).Build();
        var services = new ServiceCollection().AddLogging().AddHttpContextAccessor().AddTransient<CorrelationIdHandler>();
        services.Configure<AppOptions>(o => o.PublicUrl = "http://localhost:5173");
        services.AddMercadoPago(configuration);
        services.AddHttpClient(MercadoPagoClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => stub);
        return services.BuildServiceProvider();
    }

    private static MercadoPagoClient Client(Stub stub, TimeSpan? timeout = null) => new(
        new Factory(stub, timeout ?? TimeSpan.FromSeconds(10)),
        Options.Create(new MercadoPagoOptions { AccessToken = "test-token", WebhookSecret = "secret" }),
        NullLogger<MercadoPagoClient>.Instance);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Factory(Stub stub, TimeSpan timeout) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(stub, disposeHandler: false) { BaseAddress = new Uri(MercadoPagoRegistration.BaseAddress), Timeout = timeout };
    }

    internal sealed record Recorded(
        HttpMethod Method, string Host, string Path, string Query, string? Authorization, string? IdempotencyKey, string? Body);

    internal sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public Stub(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this((request, _) => Task.FromResult(respond(request)))
        {
        }

        public List<Recorded> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests)
            {
                Requests.Add(new Recorded(
                    request.Method,
                    request.RequestUri!.Host,
                    request.RequestUri.AbsolutePath,
                    request.RequestUri.Query,
                    request.Headers.Authorization?.ToString(),
                    request.Headers.TryGetValues("X-Idempotency-Key", out var keys) ? keys.Single() : null,
                    body));
            }

            return await respond(request, cancellationToken);
        }
    }
}
