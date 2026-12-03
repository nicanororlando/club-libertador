# Technical Spec: Club API Skeleton

## Requirements

### Layout

- Follow `.github/stacks/net-services/profile.md` › Skeleton and `club-api.overview.instructions.md`, with the modular layout: `src/ClubLibertador.Api/Modules/{Members,Billing,Catalog,Redemption}/{Public,Features}`, `Infrastructure/{Mongo,Http,Auth,Outbox,RateLimiting,Jobs}`, `Common/`.
- Each module has `{Module}Module.cs` with `Add{Module}Module(IServiceCollection, IConfiguration)` and `Map{Module}Endpoints(IEndpointRouteBuilder)`; `Program.cs` only calls them.
- `docker-compose.yml` in `services/club-api`: `mongo:8` started as a single-node replica set (`--replSet rs0` + init), port 27017; transactions need a replica set.
- NetArchTest (`tests/ClubLibertador.ArchitectureTests`): a module may reference another only through its `Public` namespace and only along the allowed edges in `.agent-os/product/architecture.md` (billing, catalog, redemption, notifications → members; redemption, notifications → catalog), written once here for all five modules (including `Notifications`, created empty); `Common`/`Infrastructure` reference no module. One test per module.

### Shared building blocks (`Common/`, `Infrastructure/`)

| Block | Contract |
|---|---|
| Envelope | `ApiResponse.Of(content)`, `ApiResponse.Page(items, offset, limit, total, request)` with `links` (`self`, `next`, `prev`); `ApiErrors.Single(code, description, field?)`; serialization `camelCase`, enums `UPPER_SNAKE_CASE` strings |
| Errors | `NotFoundException(code)`, `ConflictException(code)`, `UnprocessableException(code)`, `DependencyUnavailableException(code)` → 404/409/422/503 in one `IExceptionHandler`; FluentValidation failures → 400 `invalid_field` per field; unknown → 500 `internal_error` with a generic description |
| Paging | `PageRequest(offset, limit, sort)` binder: offset ≥ 0, 1 ≤ limit ≤ route max (default 20, max 100), allowlisted sort fields, else 400 |
| Correlation | `X-Correlation-Id` (`[A-Za-z0-9-]{8,64}` reused, otherwise a new GUID) in the log scope, response header and outbound calls |
| Current user | `ICurrentUser` (`AuthSubject`, `IsAuthenticated`) from the validated token; spec 07 adds the member and entitlements |
| Outbox | `IOutbox.Add(event, session)` inside the caller's MongoDB transaction → `outbox` collection; `OutboxDispatcher` (hosted service, job lock, polls every 2 s) invokes every `IEventHandler<T>` and records completion per handler; retries with backoff, gives up after 10 attempts with an error log and metric; handlers are idempotent |
| Transactions | `IMongoUnitOfWork.RunAsync(Func<IClientSessionHandle, Task>)` retrying `TransientTransactionError` up to 3 times |
| Rate limiting | `IRateLimiter.TryAcquire(policy, partitionKey)` backed by `rateLimits` (`{ key, window, count, expiresAt }`, atomic `$inc` upsert, TTL on `expiresAt`) shared across replicas; endpoint filter `.RequireRateLimit(policy)`; policies `default` (300/min per member or IP, on every `/api` group), `sensitive` (5/min per IP); 429 `rate_limited` + `Retry-After` |
| Job lock | `IJobLock.TryAcquireAsync(name, lease)` on `jobLocks` (`findOneAndUpdate` lease with owner id) for scheduled jobs and the outbox dispatcher |
| Clock | `TimeProvider` singleton; `BusinessTime` helper with `America/Argentina/Buenos_Aires` for "today" and calendar months |
| Personal data | `IPersonalDataSource` (`ExportAsync(memberId)`, `EraseAsync(memberId)`): a technical contract that modules implement for export and deletion (spec 10) |
| Indexes and migrations | Each module registers an `IIndexDefinitions` (ensured at startup, idempotent) and versioned `IMigration`s (applied once under a job lock, recorded in `migrations`); migrations are expand-only so the previous version keeps working (`delivery.md` › Rollback) |

### Security

- JWT bearer: authority `https://{AUTH0_DOMAIN}/`, audience `AUTH0_AUDIENCE`, `ValidAlgorithms = [RS256]`, clock skew 30 s; fallback policy = authenticated.
- **Anonymous endpoints are an explicit, tested list** (`Infrastructure/Auth/AnonymousEndpoints.cs`, each entry with method, path, rate-limit policy and reason); `AnonymousEndpointsTests` enumerates the endpoint data sources and fails when an endpoint allows anonymous access without an entry, or an entry has no endpoint. This spec registers `/api/health`, `/api/health/live`, `/api/health/ready` and `/openapi/v1.json` (Development only); later specs add theirs (07 client errors, 08 plans, 09 Mercado Pago webhook, 18 device pairing, 20 push public key).
- Middleware order: correlation id → origin secret → security headers → exception handler → authentication → authorization → rate limiting → endpoints.
- Origin secret: when `ORIGIN_SHARED_SECRET` is set, requests without `X-Origin-Secret` equal (constant time) to it or to `ORIGIN_SHARED_SECRET_PREVIOUS` → 403 `origin_forbidden`, except the platform probes `/api/health/live` and `/api/health/ready` (they return only `{ status }`). Unset locally.
- Headers on every response: the API rows of `.github/playbooks/security.md` › Security headers, `Cache-Control: no-store`, no `Server` header.
- Request body limit 1 MB (Kestrel); JSON only (415 otherwise).
- Options with `ValidateOnStart`: `Mongo:ConnectionString`, `Auth0:Domain`, `Auth0:Audience`, `Origin:SharedSecret?`, `Origin:SharedSecretPrevious?`.

### Health and contract

- Routes: see `api-spec.md`. Data (shared infrastructure collections): see `database-schema.md`.
- `services/club-api/openapi/v1.json` committed; `OpenApiContractTests` fails when the generated document differs (`UPDATE_CONTRACT=1 dotnet test` rewrites it). Spec 05 adds the `oasdiff` breaking-change check.
- OpenTelemetry traces, metrics and logs via OTLP when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (`service.name=club-api`, `service.version`, `deployment.environment`).

## Affected Components

- club-api (net-services) at `services/club-api`: created.

## Existing Pattern Reuse

- Searched for `*.csproj`: none (greenfield). Outbox, rate limiter, job lock, paging and personal-data sources are recurring patterns (events in specs 07–22, jobs in 09/22, paging in every list, export/erase in spec 10), so they are built generically here.

## Security

- Entry points: every `/api` route. Abuse cases → mitigations, each with a test: forged token (`alg: none`, wrong issuer/audience, expired) → 401 (A07); calling the origin directly → 403 (`security.md` › Origin bypass); request flood → 429 (API4); oversized body → 413; error leaking internals → generic 500 (A10).

## Delivery

- Variables (names in `delivery.md`): `MONGODB_URI` (bound to `Mongo:ConnectionString`), `AUTH0_DOMAIN`, `AUTH0_AUDIENCE`, `ORIGIN_SHARED_SECRET`, `ORIGIN_SHARED_SECRET_PREVIOUS`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_HEADERS`; `.env.example` lists them.
- `Dockerfile` (multi-stage, `mcr.microsoft.com/dotnet/aspnet:10.0`, non-root, port 8080); image build and push run in spec 06.

## Instruction Impact

### After implementation

- `club-api.overview.instructions.md`: replace the generic `Features/` tree with the modular tree above, list the shared blocks, record gate durations and test counts.

## External Dependencies

- **NetArchTest.Rules**: module boundary tests · MIT · maintained.
- Others are the profile's (MongoDB.Driver, JwtBearer, FluentValidation, Http.Resilience, OpenTelemetry, Testcontainers.MongoDb, NSubstitute, coverlet).

## Open Questions

- Docker isn't installed on the developer machine yet; integration tests and the local database need it.
