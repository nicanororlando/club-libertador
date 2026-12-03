---
applyTo: "services/club-api/tests/**"
---

# Instructions - Testing (.NET Service)

## 🎯 What Every Change Needs

| Change | Required tests |
|---|---|
| New or changed endpoint | Integration test over HTTP: success, `400`, `401`, `403`, `404`, `409` (if it writes), `503` (if it calls another service) |
| Service logic | Unit tests for every business rule and branch, with NSubstitute fakes and `FakeTimeProvider` |
| Validator | Unit tests for each rule, valid and invalid |
| Repository / query | Integration test against a real MongoDB (`ApiFactory`): filters, ownership, sorting, paging, concurrency |
| Typed HTTP client | Tests with a stub `HttpMessageHandler` (or WireMock.Net): `200`, `404`, `5xx`, timeout, malformed body |
| New index | A test or startup check that the index exists |

Don't reduce coverage on changed code. Never call a real external service or a shared database from a test.

## 🧪 Integration Tests (WebApplicationFactory + MongoDB)

Use `tests/ClubLibertador.IntegrationTests/Support/ApiFactory.cs` as the class fixture; don't write another factory. It runs the app in the `Testing` environment against its **own database `club-libertador-test-{guid}`, dropped on dispose**, with `TestAuthHandler` and a `FakeTimeProvider` (`factory.Time`, starting 2099-01-01T12:00Z):

```csharp
public sealed class GetOrderTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // factory.CreateClientAs("auth0|u-1"), factory.Services, factory.Database, factory.Time.Advance(...)
}

// Variations: subclass with a single public constructor, configured before the first request.
public sealed class OrdersFactory : ApiFactory
{
    public OrdersFactory() => WithSetting("RateLimiting:Policies:default:PermitLimit", "3")
        .WithServices(s => s.AddSingleton(Substitute.For<IPaymentsClient>()))
        .WithoutHostedService<OutboxBackgroundService>();
}
```

**Which MongoDB:** `Support/MongoServer.cs` uses `MONGO_TEST_URI` when it is set (local: `$env:MONGO_TEST_URI='mongodb://localhost:27017/?directConnection=true'`, a replica set, because the outbox uses transactions), and otherwise starts one Testcontainers `mongo:8` replica set for the whole run (CI, or any machine with Docker). Tests only ever create, use and drop `club-libertador-test-*` databases (`MongoServer` refuses other names); never point a test at another database on a shared server.

**Real tokens:** `JwtApiFactory` keeps the real JWT bearer handler and validates against the local RS256 key in `TestTokens` (`TestTokens.Create(...)`, `CreateWithoutSignature()`), on the system clock; use it for token-validation tests.

`TestAuthHandler` builds the principal from the `X-Test-Subject` header (`factory.CreateClientAs(subject)`), so each test chooses its caller. Without the header it returns no result, which proves the `401` path.

```csharp
public sealed class GetOrderTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task GetById_OrderOwnedByAnotherUser_Returns404()
    {
        await factory.SeedOrderAsync(ownerId: "u-2", publicId: "o-1");
        var client = factory.CreateClientAs("auth0|u-1");

        var response = await client.GetAsync(new Uri("/api/v1/orders/o-1", UriKind.Relative), TestContext.Current.CancellationToken);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, "order_not_found");
    }

    [Fact]
    public async Task GetById_WithoutEntitlement_Returns403()
    {
        var client = factory.CreateClientAs("auth0|no-plan");
        var response = await client.GetAsync(new Uri("/api/v1/orders/o-1", UriKind.Relative), TestContext.Current.CancellationToken);
        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }
}
```

- Each test seeds its own data with unique ids, or the fixture resets collections between tests; tests never depend on each other's data
- Documents under a TTL index (outbox, rate-limit counters, credentials, pairing codes, redemption claims) are stamped with `factory.Time`, which starts in 2099 (`ApiFactory.StartTime`), after the database server's clock, so the TTL monitor never removes them mid-test; never move a factory's clock into the past. Factories also raise `RateLimiting:StoreTimeout` to 30 s and the test `HttpClient` timeout to 10 minutes, and `DevAuthApiFactory` hashes local passwords with 1,000 PBKDF2 iterations, so a loaded machine doesn't turn fail-closed routes into 503 or long seeds into client timeouts
- Wall-clock measurements (latency) are `[Fact(Explicit = true)]` and run on demand (`-- xUnit.Explicit=only`), never in the gate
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

- Project per kind: `tests/ClubLibertador.UnitTests`, `tests/ClubLibertador.IntegrationTests`, `tests/ClubLibertador.ArchitectureTests` (module boundaries); folders mirror `src/`
- Name tests `Method_Scenario_ExpectedResult`
- Build data with small builders (`Orders.Shipped(...)`); no shared mutable static state
- Use xUnit `Assert` (or Shouldly). Check the license before adding an assertion library: FluentAssertions 8+ requires a commercial license for commercial use
- No `Thread.Sleep` / `Task.Delay` waits; no reliance on test ordering
- Integration tests need Docker running (Testcontainers) or `MONGO_TEST_URI` set to a replica set
- Run `dotnet test` before committing
