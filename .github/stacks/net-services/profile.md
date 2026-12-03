# Stack Profile: `net-services`

| Field | Value |
|---|---|
| Id | `net-services` |
| Version | 1.0.0 |
| Kind | service |
| Summary | .NET (ASP.NET Core minimal APIs) backend service that owns its data in MongoDB, with JWT auth, resilient outbound HTTP, and optional Redis caching |
| Fits | Microservices (service role, see `.github/playbooks/architecture/microservices.md`); a modular monolith on .NET (one service, one module per feature folder group) |
| Detect (existing code) | `*.csproj` with `Microsoft.NET.Sdk.Web` and `MongoDB.Driver`; `MapGroup` endpoints |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name | `orders-svc` |
| `<component-path>` | Folder (never the repo root) | `services/orders-svc` |
| `<service-name>` | Service name used in docs and config | `orders-svc` |
| `<Service>` | PascalCase name used in project names | `Orders` (`src/Orders.Api`) |
| `<port>` | Local HTTP port | `5080` |
| `<database>` | MongoDB database | `orders` |
| `<consumers>` | Who calls it | `orders-remote`, `billing-svc` |
| `<access-rule>` | Depends on the role in `architecture.md`. **Internal service** (behind a BFF): "It is never called directly by browsers; browser traffic arrives through a remote/BFF." **Browser-facing** (a modular monolith or a single API without a BFF): "Browsers call it directly, so it also owns CORS (explicit origin allowlist), cookie or token handling for browser clients, and rate limiting." | (one of the two sentences) |

**Optional sections:** use the current .NET LTS; delete the Redis rows and rules if nothing is cached, and the outbound HTTP rules if the service calls nothing.

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Stack, commands, layout, request flow, patterns, "don't use", spec & task requirements |
| `critical-rules.instructions.md` | `<component-path>/**` | Async, security, dates, MongoDB, outbound HTTP, DI, logging, secrets |
| `api-standards.instructions.md` | `<component-path>/**/*.cs` | How the service implements `.github/playbooks/architecture/api-conventions.md` |
| `testing.instructions.md` | `<component-path>/tests/**` | Unit, integration (WebApplicationFactory + Testcontainers), repository, and HTTP client tests |
| `definition-of-done.instructions.md` | `<component-path>/**` | Validation gate and checklist |

## Validation gate

```bash
dotnet build -warnaserror && dotnet test && dotnet format --verify-no-changes
```

## Skeleton (first spec for this component)

1. `dotnet new sln`, `dotnet new web -o src/<Service>.Api`, `dotnet new xunit -o tests/<Service>.UnitTests`, and `dotnet new xunit -o tests/<Service>.IntegrationTests`; add `global.json`, `Directory.Build.props` (nullable, `TreatWarningsAsErrors`, `AnalysisLevel` `latest-recommended`), `Directory.Packages.props`, and `.editorconfig`
2. Add the packages: `MongoDB.Driver`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `FluentValidation`, `Microsoft.Extensions.Http.Resilience`, OpenAPI, `OpenTelemetry.Extensions.Hosting` with ASP.NET Core, HttpClient, and MongoDB instrumentation and the OTLP exporter (resource attributes per `.github/playbooks/observability.md`), and in tests NSubstitute, `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers.MongoDb`, `Microsoft.Extensions.TimeProvider.Testing`, `coverlet.msbuild` (80% line threshold in CI)
3. Create the layout: `Features/`, `Infrastructure/{Mongo,Http,Auth,Caching}`, `Common/` (`ApiResponse`, `ApiErrors`, paging, `GlobalExceptionHandler`), and `Program.cs` as a composition root with `public partial class Program;`
4. Configure the JWT bearer with a fallback policy, the `HasScope` helper, health checks with a MongoDB check at `/api/health` returning `{ status, version }` (version = the commit SHA injected at build), the options with `ValidateOnStart`, and a `docker-compose.yml` with `mongo`
5. Add one feature with endpoint, service, repository, validator, unit tests, and integration tests (`401`, `403`, not-owned `404`)
6. Copy `ci.yml` to `.github/workflows/<component>-ci.yml`, fill its placeholders, and add the shared paths it depends on (`packages/...`, root config) to its `PATHS` pattern
7. Run the validation gate and record the measured durations in the overview's **Build & Validation** section

## Common issues

| Symptom | Cause | Fix |
|---|---|---|
| Integration tests fail to start | Docker isn't running (Testcontainers) | Start Docker Desktop or the Docker daemon |
| `GuidSerializer` errors with driver 3.x | No Guid representation registered | Register `GuidSerializer(GuidRepresentation.Standard)` once at startup |
