---
applyTo: "<component-path>/**"
---

# <component> — Stack Overview (`net-services`)

Trust these instructions. Search the codebase only when something here is missing, fails, or no longer matches the code.

## What This Component Is

`<service-name>` is an **ASP.NET Core minimal API service** that **owns its data** in MongoDB (database `<database>`). It is called by `<consumers>`. <access-rule> It is responsible for:

- The business rules on its data, and the data's integrity (validation, concurrency, indexes)
- Exposing a documented, versioned REST API (OpenAPI)
- Validating the caller's JWT and enforcing authorization on every endpoint
- Calling other services resiliently when it needs their data
- Caching shared reference data (optional, Redis)

**Consumers** (delete if there's only one): `external` traffic from end users (through a remote/BFF, or directly from the browser when the access rule above says so) and `internal` service-to-service traffic with client-credentials tokens. Each has its own authorization policies.

## Tech Stack

| Area | Choice |
|---|---|
| Runtime | The current .NET LTS (`net10.0` as of 2026; see `TargetFramework` and `global.json`) |
| Web | ASP.NET Core **minimal APIs** with route groups (`MapGroup`) and `TypedResults`; no MVC controllers |
| Persistence | MongoDB with the official `MongoDB.Driver`; a repository per aggregate |
| Auth | `Microsoft.AspNetCore.Authentication.JwtBearer`, authorization policies, a fallback policy requiring authenticated users |
| Outbound HTTP | Typed clients from `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience` (`AddStandardResilienceHandler` with `Retry.DisableForUnsafeHttpMethods()`) |
| Caching | `IDistributedCache` with Redis (`Microsoft.Extensions.Caching.StackExchangeRedis`), or `HybridCache`, reference data only |
| Validation | FluentValidation, run through an endpoint filter |
| Configuration | Options pattern (`IOptions<T>`) with `ValidateDataAnnotations()` and `ValidateOnStart()` |
| API docs | `Microsoft.AspNetCore.OpenApi` (`AddOpenApi` / `MapOpenApi`) |
| Logging | `ILogger<T>` with message templates; `[LoggerMessage]` source generation on hot paths |
| Health | ASP.NET Core health checks with a MongoDB check, served at `/api/health` as `{ status, version }` (the delivery health contract) |
| Tests | xUnit, NSubstitute, `WebApplicationFactory<Program>`, Testcontainers (`Testcontainers.MongoDb`), `FakeTimeProvider` |
| Quality | Nullable reference types on, `TreatWarningsAsErrors`, .NET analyzers (`AnalysisLevel` `latest-recommended`), `.editorconfig`, `dotnet format` |
| Packages | Central package management (`Directory.Packages.props`) |

Always check `Directory.Packages.props` and the `.csproj` files for exact versions before using a library API.

## Build & Validation

Run from `<component-path>`.

```bash
dotnet restore
dotnet build -warnaserror                           # analyzers and nullable warnings fail the build
dotnet test                                         # unit + integration tests (integration needs Docker for Testcontainers)
dotnet format --verify-no-changes                   # formatting and code-style check
dotnet run --project src/<Service>.Api              # run locally on <port>
dotnet test --collect:"XPlat Code Coverage"         # coverage (coverlet)
```

**Local endpoints:** `http://localhost:<port>/api/health` · `http://localhost:<port>/openapi/v1.json`

**Local configuration:** `appsettings.json` (no secrets) + `appsettings.Development.json`; secrets from `dotnet user-secrets` locally and environment variables or a secret store when deployed. A local MongoDB comes from `docker compose up mongo` (or any MongoDB 7+).

## Project Layout

```
src/<Service>.Api/
├── Program.cs                     Composition root only: services, middleware, MapXxxEndpoints() calls
├── Features/
│   └── {Feature}/                 One folder per feature (vertical slice)
│       ├── {Feature}Endpoints.cs  MapGroup + endpoint handlers (thin)
│       ├── {Feature}Service.cs    Business rules, authorization on data, orchestration
│       ├── {Feature}Repository.cs MongoDB access for this aggregate
│       ├── {Feature}Validator.cs  FluentValidation rules for requests
│       ├── {Feature}Registration.cs  AddXxxFeature(this IServiceCollection)
│       └── Models/                Documents (persistence), requests, responses
├── Infrastructure/
│   ├── Mongo/                     Client/database registration, serializers, index initializer, migrations
│   ├── Http/                      Typed clients for other services
│   ├── Auth/                      Policies, scope helpers, current-user accessor
│   └── Caching/
└── Common/                        ApiResponse/ApiError envelope, paging, exception handler, constants
tests/
├── <Service>.UnitTests/           Services, validators, mappers
└── <Service>.IntegrationTests/    WebApplicationFactory + Testcontainers MongoDB
```

Modular monolith: group features under `Modules/{Module}/` with a `Public/` folder (the only types other modules may use) and one architecture test (NetArchTest) per module that fails on cross-module internal references. New feature code goes in its feature folder. Only shared infrastructure goes in `Infrastructure/` or `Common/`.

## Request Flow

```
Endpoint  (Features/{Feature}/{Feature}Endpoints.cs — route group, policy, validation filter, status mapping)
  → Service  (business rules, ownership/tenant authorization, orchestration)
    → Repository  (typed MongoDB queries with filters, projections, limits)
    → Typed HTTP client  (other services; resilience handler, mapped errors)
```

**Status mapping:** invalid input → `400`; no or invalid token → `401`; authenticated without the required policy → `403`; not found, **or not owned by the caller** → `404`; concurrency or uniqueness conflict → `409`; a dependency unavailable → `503`; anything unexpected → `500` via the global exception handler. Every error body uses the envelope in `.github/playbooks/architecture/api-conventions.md`.

## Core Patterns

### Endpoints

```csharp
public static class OrdersEndpoints
{
    public static IEndpointRouteBuilder MapOrdersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/orders")
            .WithTags("Orders")
            .RequireAuthorization(Policies.OrdersRead);

        group.MapGet("/{orderId}", GetById)
            .WithName("getOrderById")
            .WithSummary("Returns one order owned by the caller");

        return app;
    }

    private static async Task<Results<Ok<ApiResponse<OrderResponse>>, NotFound<ApiErrorResponse>>> GetById(
        string orderId, ICurrentUser user, OrdersService service, CancellationToken ct)
    {
        var order = await service.GetForOwnerAsync(user.Id, orderId, ct);
        return order is null
            ? TypedResults.NotFound(ApiErrors.Single("order_not_found", "Order not found"))
            : TypedResults.Ok(ApiResponse.Of(order));
    }
}
```

### Repository

```csharp
public sealed class OrdersRepository(IMongoDatabase database)
{
    private readonly IMongoCollection<OrderDocument> _orders = database.GetCollection<OrderDocument>("orders");

    public async Task<OrderDocument?> FindForOwnerAsync(string ownerId, string orderId, CancellationToken ct) =>
        await _orders.Find(o => o.PublicId == orderId && o.OwnerId == ownerId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<OrderDocument>> ListForOwnerAsync(string ownerId, int offset, int limit, CancellationToken ct) =>
        await _orders.Find(o => o.OwnerId == ownerId)
            .SortByDescending(o => o.CreatedAt).ThenBy(o => o.PublicId)
            .Skip(offset).Limit(limit)
            .ToListAsync(ct);
}
```

Every filter and sort above is backed by an index created in `Infrastructure/Mongo` (here `{ ownerId: 1, createdAt: -1, publicId: 1 }`).

### Composition root (essentials)

```csharp
builder.Host.UseDefaultServiceProvider(o => { o.ValidateScopes = true; o.ValidateOnBuild = true; });

builder.Services.AddAuthentication().AddJwtBearer();   // authority/audience from configuration
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(Policies.OrdersRead, p => p.RequireAssertion(ctx => ctx.User.HasScope("orders:read")));

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddMongo(builder.Configuration);       // singleton IMongoClient, serializers, index initializer
builder.Services.AddOrdersFeature();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/api/health", new() { ResponseWriter = HealthWriter.StatusAndVersion }).AllowAnonymous(); // { status, version }
app.MapOrdersEndpoints();

public partial class Program;                            // for WebApplicationFactory<Program>
```

Scopes arrive as one space-separated claim, named `scope` (most identity providers) or `scp` (Microsoft Entra ID), so policies use the shared `HasScope` helper, which reads both, instead of `RequireClaim(...)`.

## What NOT to Use

| Don't use | Use instead |
|---|---|
| MVC controllers, `[ApiController]` | Minimal APIs with `MapGroup` and `TypedResults` |
| `.Result`, `.Wait()`, `GetAwaiter().GetResult()`, `async void` | `async`/`await` all the way, with `CancellationToken` |
| `new HttpClient()` | Typed clients from `IHttpClientFactory` with the resilience handler |
| `DateTime.Now`, `DateTime.UtcNow` in logic | Injected `TimeProvider` (`GetUtcNow()`) |
| `DateTimeOffset` fields in Mongo documents (stored as an array by default) | `DateTime` in UTC in documents, `DateTimeOffset` in API models |
| Filters built from strings or raw JSON, `$where`, unescaped `$regex` | `Builders<T>.Filter` / LINQ expressions, `Regex.Escape` for user text |
| Mocking `IMongoCollection<T>` | Repository tests against a Testcontainers MongoDB |
| Exposing `ObjectId` / `_id` in the API | A separate public id (`PublicId`, string or UUID) |
| String interpolation in log calls | Message templates with named placeholders |
| Secrets in `appsettings*.json` | User secrets locally; environment variables or a secret store when deployed |
| `Newtonsoft.Json` for new code | `System.Text.Json` |

## Spec & Task Requirements

When a spec touches this component:

- **New or changed endpoints:** write `sub-specs/api-spec.md` following `.github/playbooks/architecture/api-conventions.md`: route group, policy (scope), ownership/tenant rule, parameters with limits, the response envelope, and **every** status code
- **New or changed data:** write `sub-specs/database-schema.md`: collection, document shape, public id, **every index** (one per filter and sort), concurrency (`Version`), and a migration for renames or type changes
- **Tests per endpoint:** integration tests over HTTP with Testcontainers (success, `400`, `401`, `403`, not-owned `404`, `409` for writes, `503` for outbound calls), unit tests for each business rule and validator, and repository tests against a real MongoDB
- **New outbound dependency:** a typed client with the resilience handler and mapped errors; the dependency is recorded in `.agent-os/product/architecture.md`
- **Cross-environment:** new or changed endpoints get `automation` API specs (`api/`: `@regression`, `@smoke` for the critical path, and `401`/`403`/not-owned `404` checks)
- **Expected deliverables** are verifiable with sample requests against `/openapi/v1.json` or Swagger UI and the test suite

## Agent Behavior: Be Critical, Not Compliant

- Push back when a request would break a rule here or in the instruction files (sync-over-async, an endpoint without authorization, a query without an index or a limit, `ObjectId` in the API, `DateTime.Now`, secrets in config, a controller in a minimal API codebase). Explain why and propose the compliant alternative. The developer has the final say once the tradeoff is clear.
- Prefer the existing pattern in the same feature folder over a new approach.
- Proactively flag missing tests, missing indexes, unhandled error paths, and authorization gaps.
