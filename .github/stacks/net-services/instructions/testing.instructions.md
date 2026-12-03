---
applyTo: "<component-path>/tests/**"
---

# Instructions - Testing (.NET Service)

## 🎯 What Every Change Needs

| Change | Required tests |
|---|---|
| New or changed endpoint | Integration test over HTTP: success, `400`, `401`, `403`, `404`, `409` (if it writes), `503` (if it calls another service) |
| Service logic | Unit tests for every business rule and branch, with NSubstitute fakes and `FakeTimeProvider` |
| Validator | Unit tests for each rule, valid and invalid |
| Repository / query | Integration test against a real MongoDB (Testcontainers): filters, ownership, sorting, paging, concurrency |
| Typed HTTP client | Tests with a stub `HttpMessageHandler` (or WireMock.Net): `200`, `404`, `5xx`, timeout, malformed body |
| New index | A test or startup check that the index exists |

Don't reduce coverage on changed code. Never call a real external service or a shared database from a test.

## 🧪 Integration Tests (WebApplicationFactory + Testcontainers)

```csharp
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MongoDbContainer _mongo = new MongoDbBuilder().Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Mongo:ConnectionString", _mongo.GetConnectionString());
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(TestAuthHandler.Scheme)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, _ => { });
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        });
    }

    public Task InitializeAsync() => _mongo.StartAsync();
    public new Task DisposeAsync() => _mongo.DisposeAsync().AsTask();
}
```

`TestAuthHandler` builds the principal from test headers (user id, scopes), so each test chooses its caller. Without the header it returns no result, which proves the `401` path.

```csharp
public sealed class GetOrderTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task GetById_OrderOwnedByAnotherUser_Returns404()
    {
        await factory.SeedOrderAsync(ownerId: "u-2", publicId: "o-1");
        var client = factory.CreateClientAs(userId: "u-1", scopes: "orders:read");

        var response = await client.GetAsync("/api/v1/orders/o-1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("order_not_found", body!.Errors[0].Code);
    }

    [Fact]
    public async Task GetById_WithoutScope_Returns403()
    {
        var client = factory.CreateClientAs(userId: "u-1", scopes: "");
        var response = await client.GetAsync("/api/v1/orders/o-1");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
```

- Each test seeds its own data with unique ids, or the fixture resets collections between tests; tests never depend on each other's data
- Assert the status **and** the envelope (`code`, `field`), and that `5xx` descriptions are generic
- Replace other services' typed clients with stubs in `ConfigureTestServices`

## 🔁 Unit Tests

```csharp
[Fact]
public async Task Cancel_AfterShipping_ReturnsConflict()
{
    var time = new FakeTimeProvider(Now);
    var repository = Substitute.For<IOrdersRepository>();
    repository.FindForOwnerAsync("u-1", "o-1", Arg.Any<CancellationToken>()).Returns(Orders.Shipped("o-1"));
    var service = new OrdersService(repository, time);

    var result = await service.CancelAsync("u-1", "o-1", CancellationToken.None);

    Assert.Equal(OrderError.AlreadyShipped, result.Error);
    await repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
}
```

- Fake time with `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`); never depend on the wall clock
- Mock interfaces you own (repositories, typed clients), never the MongoDB driver

## 🌐 Typed HTTP Client Tests

Use a stub `HttpMessageHandler` (or WireMock.Net) behind the real typed client, and assert both the mapping and the outbound request (method, path, query, correlation id, token type). Cover `5xx`, timeouts (a handler that delays past the timeout), and a non-JSON body.

## ✍️ Conventions

- Project per kind: `tests/<Service>.UnitTests`, `tests/<Service>.IntegrationTests`; folders mirror `src/`
- Name tests `Method_Scenario_ExpectedResult`
- Build data with small builders (`Orders.Shipped(...)`); no shared mutable static state
- Use xUnit `Assert` (or Shouldly). Check the license before adding an assertion library: FluentAssertions 8+ requires a commercial license for commercial use
- No `Thread.Sleep` / `Task.Delay` waits; no reliance on test ordering
- Integration tests need Docker running (Testcontainers)
- Run `dotnet test` before committing
