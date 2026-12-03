---
applyTo: "services/club-api/**"
---

# club-api — Stack Overview (`net-services`)

Trust these instructions. Search the codebase only when something here is missing, fails, or no longer matches the code.

## What This Component Is

`club-api` is an **ASP.NET Core minimal API service** that **owns its data** in MongoDB (database `club-libertador` per environment; `club-libertador-local` for local development, `club-libertador-test-{guid}` per test class). It is called by `web (browser, same origin), Mercado Pago webhooks, counter devices`. Browsers call it directly through the same origin (`/api` routed by the Cloudflare edge), so it also owns the browser-facing concerns: an exact Origin allowlist per environment instead of CORS, bearer-token handling for the SPA, the counter-device cookie, and rate limiting. It is responsible for:

- The business rules on its data, and the data's integrity (validation, concurrency, indexes)
- Exposing a documented, versioned REST API (OpenAPI)
- Validating the caller's JWT and enforcing authorization on every endpoint
- Calling external APIs resiliently (Mercado Pago, Cloudinary, Auth0)

**Consumers**, each with its own authentication and authorization policies: members, business owners and admins from the browser (Auth0 bearer token, entitlements loaded from `members` per request); counter devices (the shop's paired phones, a hashed device credential in a `__Host-` cookie with an `Origin` check); and Mercado Pago webhooks (anonymous, `x-signature` verified). There is no internal service-to-service traffic.

**Modules** (`Modules/{Module}/`, see `.agent-os/product/architecture.md`): `members`, `billing`, `catalog`, `redemption`, `notifications`, plus the technical `shared` (`Common/` and `Infrastructure/`). Each owns its collections and exposes only `Public/` interfaces and outbox events. Allowed edges: billing, catalog, redemption, notifications → members; redemption, notifications → catalog (`tests/ClubLibertador.ArchitectureTests`).

## Tech Stack

| Area | Choice |
|---|---|
| Runtime | The current .NET LTS (`net10.0` as of 2026; see `TargetFramework` and `global.json`) |
| Web | ASP.NET Core **minimal APIs** with route groups (`MapGroup`) and `TypedResults`; no MVC controllers |
| Persistence | MongoDB with the official `MongoDB.Driver`; a repository per aggregate |
| Auth | `Microsoft.AspNetCore.Authentication.JwtBearer`, authorization policies, a fallback policy requiring authenticated users |
| Outbound HTTP | Typed clients from `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience` (`AddStandardResilienceHandler` with `Retry.DisableForUnsafeHttpMethods()`) |
| Validation | FluentValidation, run through an endpoint filter |
| Configuration | Options pattern (`IOptions<T>`) with `ValidateDataAnnotations()` and `ValidateOnStart()` |
| API docs | `Microsoft.AspNetCore.OpenApi` (`AddOpenApi` / `MapOpenApi`) |
| Logging | `ILogger<T>` with message templates; `[LoggerMessage]` source generation on hot paths |
| Health | ASP.NET Core health checks with a MongoDB check, served at `/api/health` as `{ status, version }` (the delivery health contract) |
| Tests | xUnit v3, NSubstitute, `WebApplicationFactory<Program>`, Testcontainers (`Testcontainers.MongoDb`) or `MONGO_TEST_URI`, `FakeTimeProvider`, NetArchTest (module boundaries), coverlet.msbuild |
| Quality | Nullable reference types on, `TreatWarningsAsErrors`, .NET analyzers (`AnalysisLevel` `latest-recommended`), `.editorconfig`, `dotnet format` |
| Packages | Central package management (`Directory.Packages.props`) |

Always check `Directory.Packages.props` and the `.csproj` files for exact versions before using a library API.

## Build & Validation

Run from `services/club-api`.

```bash
dotnet restore
dotnet build -warnaserror                           # analyzers and nullable warnings fail the build (~10 s warm)
dotnet test                                         # architecture + unit + integration tests (~21 s warm)
dotnet format --verify-no-changes                   # formatting and code-style check (~43 s)
dotnet run --project src/ClubLibertador.Api         # run locally on 5080 (Development)
dotnet test --no-build -m:1 /p:CollectCoverage=true /p:CoverletOutput=$PWD/TestResults/ /p:MergeWith=$PWD/TestResults/coverage.json "/p:CoverletOutputFormat=json%2ccobertura"   # merged coverage (~38 s)
UPDATE_CONTRACT=1 dotnet test --filter OpenApiContractTests   # rewrite openapi/v1.json after a reviewed API change
```

Validation gate: `dotnet build -warnaserror && dotnet test && dotnet format --verify-no-changes`, plus line coverage ≥ 80% on the **merged** report (CI checks it after all projects; coverlet's `/p:Threshold` would check each project's partial result). Measured on 2026-12-02 (developer machine, warm build, `MONGO_TEST_URI`): build 4–12 s, tests about 90–200 s, format 22 s, merged coverage run about 280 s on a loaded machine; 1,183 tests after specs 20, 22 and the club-api part of 23 (11 architecture, 634 unit, 538 integration, plus the explicit latency measurement; integration suite about 3–3.5 min on a loaded machine; 1,212 on 2026-12-03 after the security fixes: 11, 646, 555); merged coverage 98.2% line, 89.8% branch (generated code under `obj/` excluded in `Directory.Build.props`). Redemption verify in-process (`Redeem_Latency_P95IsUnder300Milliseconds`, explicit: `dotnet test --filter Redeem_Latency -- xUnit.Explicit=only`): p50 29 ms, p95 35 ms (SLO 300 ms). Local seed (`POST /api/v1/admin/seed`, or at startup with `Seed:OnStartup`): about a second the first time (measured before billing and businesses joined it), about 30 ms when everything is already seeded.

**Integration tests' MongoDB:** with `MONGO_TEST_URI` set (for example `mongodb://localhost:27017/?directConnection=true`, a replica set) they use that server; otherwise Testcontainers starts one `mongo:8` replica set (needs Docker; CI). Either way each test class gets its own `club-libertador-test-{guid}` database and drops it.

**Local endpoints:** `http://localhost:5080/api/health` · `http://localhost:5080/openapi/v1.json` (only when `OpenApi:Enabled`, set in Development)

**Local configuration:** `appsettings.json` (no secrets) + `appsettings.Development.json` (`club-libertador-local`, placeholder Auth0 values, OpenAPI on, the local substitutes below and `Seed:OnStartup`, `App:PublicUrl` `http://localhost:5173`, bootstrap admin `admin@club.local`); real Auth0 values from `dotnet user-secrets`, and environment variables or a secret store when deployed (`MONGODB_URI` with the database in the path, `AUTH0_DOMAIN`, `AUTH0_AUDIENCE`, `ORIGIN_SHARED_SECRET` (required outside Development: startup fails without it), `ORIGIN_SHARED_SECRET_PREVIOUS`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_HEADERS`, `DEPLOYMENT_ENVIRONMENT`, `APP_PUBLIC_URL`, `MERCADOPAGO_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET`, `CLOUDINARY_URL`, `CREDENTIAL_SIGNING_KEY`, `CREDENTIAL_SIGNING_KEY_PREVIOUS`, `VAPID_PUBLIC_KEY`, `VAPID_PRIVATE_KEY`, `VAPID_SUBJECT`, optional `Mongo__MaxConnectionPoolSize`/`Mongo__ServerSelectionTimeout`/`Mongo__ConnectTimeout`/`Mongo__WaitQueueTimeout`; see `.env.example`). A local MongoDB comes from `docker compose up mongo` (single-node replica set `rs0`; the outbox needs transactions) or any MongoDB 6+ replica set. Image: `Dockerfile` (non-root, port 8080, `--build-arg SOURCE_REVISION=<sha>` sets the health `version`; `appsettings.Development.json` is excluded from the publish output and the build context, and the image build fails if it is there). CI: `.github/workflows/club-api-ci.yml`.

## Project Layout

```
services/club-api/
├── ClubLibertador.slnx · global.json · Directory.Build.props · Directory.Packages.props · .editorconfig
├── docker-compose.yml · Dockerfile · .env.example
├── openapi/v1.json                       Committed contract; OpenApiContractTests fails on drift
├── src/ClubLibertador.Api/
│   ├── Program.cs                        Composition root only: AddClubXxx()/Add{Module}Module(), UseClubPipeline(), Map…Endpoints()
│   ├── Modules/
│   │   └── {Members,Billing,Catalog,Redemption,Notifications}/
│   │       ├── {Module}Module.cs         Add{Module}Module(IServiceCollection, IConfiguration) + Map{Module}Endpoints(IEndpointRouteBuilder)
│   │       ├── Public/                   The only types other modules may use (interfaces, DTOs, events)
│   │       └── Features/{Feature}/       Vertical slice: Endpoints, Service, Repository, Validator, Models/, the module's IIndexDefinitions
│   ├── Infrastructure/
│   │   ├── Auth/                         JWT bearer (Auth0), fallback policy, ICurrentUser, AnonymousEndpoints.cs, 401/403 envelope
│   │   ├── Http/                         Correlation id, security headers, origin secret, request guard (1 MB, JSON only), pipeline order, OpenAPI, AddClubDefaults() for typed clients
│   │   ├── Mongo/                        Client, conventions (camelCase, standard Guid), IMongoUnitOfWork, IIndexDefinitions, IMigration + runner
│   │   ├── Outbox/                       IDomainEvent, IOutbox, IEventHandler<T>, AddEventHandler<TEvent, THandler>(), dispatcher
│   │   ├── RateLimiting/                 IRateLimiter (MongoDB, shared by replicas), policies, .RequireRateLimit(policy)
│   │   ├── Jobs/                         IJobLock (lease lock in jobLocks)
│   │   ├── Retention/                    IRetentionJob, RetentionScheduler (02:30, job lock), metrics, POST /api/v1/admin/retention/run (Development, N2a)
│   │   ├── Substitutes/ · DevAuth/       Local development substitutes (DEC-010): startup guard + warning; local identity provider
│   │   ├── Media/                        IImageStorage: Cloudinary (signed upload tickets, Admin API) or the local disk; ImageHeader (magic bytes), PlaceholderImage (seed)
│   │   ├── Seed/                         ISeedContributor, SeedContext, DemoAccounts, SeedRunner + POST /api/v1/admin/seed (Development, N2a)
│   │   ├── Health/                       /api/health, /live, /ready; AppVersion
│   │   └── Observability/                OpenTelemetry (OTLP when configured), ClubApiMeter
│   └── Common/                           ApiResponse/ApiErrors envelope, ApiException types + GlobalExceptionHandler, PageRequest, ValidationFilter, BusinessTime, IPersonalDataSource
└── tests/
    ├── ClubLibertador.ArchitectureTests/ NetArchTest module boundaries (one test per module) + Common/Infrastructure reference no module
    ├── ClubLibertador.UnitTests/         Services, validators, mappers, shared blocks (Common/, Infrastructure/ folders mirror src)
    └── ClubLibertador.IntegrationTests/  ApiFactory (WebApplicationFactory) + MongoDB; Support/ has ApiFactory, TestAuthHandler, TestTokens
```

Modular monolith: each module's code stays under `Modules/{Module}/`; other modules use only its `Public/` namespace, along the allowed edges, and `ModuleBoundaryTests` fails otherwise. New feature code goes in its module's feature folder. Only shared infrastructure goes in `Infrastructure/` or `Common/`, and they never reference a module.

### Shared building blocks (reuse; don't rebuild)

| Need | Use |
|---|---|
| Success / error body | `ApiResponse.Of(x)`, `ApiResponse.Page(items, offset, limit, total, request)`; `ApiErrors.Single(code, description, field?)`, codes in `ErrorCodes` |
| 404 / 409 / 422 / 503 | Throw `NotFoundException(code)`, `ConflictException(code)`, `UnprocessableException(code)`, `DependencyUnavailableException(code)`; `GlobalExceptionHandler` maps them (and FluentValidation → 400 `invalid_field`, anything else → generic 500) |
| Request validation | `.Validate<TRequest>()` on the route (runs the registered `IValidator<TRequest>`) |
| Paging | A `PageRequest` handler parameter + `.WithPaging(new PagingOptions(DefaultLimit, MaxLimit, SortFields, DefaultSort))` |
| Caller | `ICurrentUser` (`AuthSubject`, `MemberId`, `EffectivePlan`, `Entitled`, `IsAdmin`, `EmailVerified`, `MfaSatisfied`), filled once per request by member resolution (projected read; the resolved member is reused by `GET /users/me`) |
| Access policies | `Infrastructure/Auth/Policies.cs`: `MemberUnverified`, `Member` (email verified), `Subscriber` (entitled or admin), `Entitled` (entitled, admins too: the live credential), `Business` (entitled + BUSINESS/PREMIUM), `Admin` (admin + MFA claim); 403 codes `email_not_verified`, `subscription_required`, `business_plan_required`, `admin_required`, `mfa_required`; deleted accounts → 401 `account_deleted` |
| Entitlement rule | Only in `Modules/Members/Features/Members/EntitlementRule.cs`; other modules use `Members.Public.IEntitlements`, never their own copy |
| Reference data | `ReferenceDataSeeder<T>` (upsert by code at startup, after indexes and migrations; entries removed from configuration are deactivated, never deleted) |
| Transaction | `IMongoUnitOfWork.RunAsync(session => …, ct)`: retries `TransientTransactionError` up to 6 attempts with exponential backoff and jitter (10–500 ms); still conflicting → `DependencyUnavailableException` 503 `service_busy` (never 500). Services that turn a lost race into a 409 catch `DependencyUnavailableException { Code: MongoUnitOfWork.BusyCode }`. Never write a shared \
| Cross-module side effect | `IOutbox.AddAsync(event, session, ct)` inside the transaction; subscribe with `services.AddEventHandler<TEvent, THandler>()`; handlers are idempotent (retried with backoff, give up after 10); metrics `club_api.outbox.handler_failures{event.type}` and the gauge `club_api.outbox.pending` (`OutboxBacklog`, sampled every 30 s, capped at 100,000) |
| Rate limit | `default` applies to every `/api` route and fails open if MongoDB doesn't answer within 2 s; `.RequireRateLimit(RateLimitPolicies.Sensitive)` (and other abuse-prone policies) set `FailClosed` → 503 `dependency_unavailable` during an outage |
| Scheduled job | Run under `IJobLock.TryAcquireAsync(name, lease, ct)` |
| Data retention (spec 22) | An `IRetentionJob` per module (`Name`, `RunAsync(RetentionRun, ct)` → counts), run nightly at 02:30 business time by `RetentionScheduler` under the `retention` lock; batches of 500 via `run.InBatchesAsync` while `run.HasTime` (5-minute budget per job; selection by age, so the next night resumes); metrics `retention_processed_total{retention.job,action}`, `retention_job_failures_total{retention.job}`. Jobs: redemption (anonymize after 24 months), billing (payments, ended subscriptions after 10 years), catalog (ended/deleted promotions + images after 12 months), catalog-uploads (`imageUploads` tickets issued over 2 hours ago: the stored image no promotion shows is deleted, then the ticket; tickets have no TTL, so an unconfirmed upload always keeps a reference), notifications (subscriptions idle 180 days), members (deletions incomplete after 24 h re-published, accounts marked over 30 days ago purged); everything else by TTL (`security.md` §3) |
| "Today", calendar months | `BusinessTime` (America/Argentina/Buenos_Aires) over the injected `TimeProvider` |
| Indexes / data changes | Register an `IIndexDefinitions` per module; `IMigration` with id `{module}-{nnn}-{name}` (expand-only) |
| Personal data | Implement `IPersonalDataSource` in each module that stores personal data: `PersonalDataExporter` (export) and `MemberDeletionRequestedHandler` (deletion, one recorded step per source; the `memberDeletions` record keeps the identity subject only until it completes; runbook `docs/runbooks/account-deletion.md`) call every registration |
| Cookie route (CSRF) | `.RequireSameOrigin()`: unsafe methods need `Origin` equal to `APP_PUBLIC_URL`'s origin, else 403 `origin_not_allowed` |
| Optional JSON body on `DELETE` | `.WithOptionalJsonBody<T>()` + `OptionalJsonBody.ReadAsync<T>` (a body parameter would make routing skip body-less requests) |
| Demo data (local, n2a) | An `ISeedContributor` per module (`Name`, `Order` from `SeedOrder`, `Version`; create only what's missing; synthetic `@example.com` data from `SeedContext.Random`; publish ids for later contributors). Profiles (`ISeedContributor.Profile`): `demo` (default), `capacity` (spec 23: `Seed:Capacity:*`, default 10,000 members, 150 businesses, 140 promotions, 50,000 redemptions over 12 months; bulk `SeedBulk.InsertMissingAsync` with `SeedIds`/`CapacityOptions` deterministic ids) and `retention` (spec 22: a few records past each period), selected with `?profile=`. `POST /api/v1/admin/seed` exists only when `ASPNETCORE_ENVIRONMENT` is `Development` or `N2a` (prod: `Production`, route 404); markers in `seedRuns` |
| Local substitute (DEC-010) | Behind the real integration's interface, enabled only by a setting in `appsettings.Development.json`, endpoints under `/api/dev/…` or `/api/dev-auth/…` with `.ExcludeFromDescription()`; `DevSubstitutes` refuses to start outside `Development` when `DevAuth:Enabled`, `MercadoPago:Mode=Fake` or `Media:Mode=Local`, and also in `Development` when the process looks deployed (`DEPLOYMENT_ENVIRONMENT` other than `local`, or `ORIGIN_SHARED_SECRET` set; Terraform sets both on every container), and logs one warning listing them |
| Anonymous route | `.AllowAnonymous()` + `.RequireRateLimit(…)` + an entry in `Infrastructure/Auth/AnonymousEndpoints.cs` (`AnonymousEndpointsTests`) |
| Outbound client | `services.AddHttpClient<TClient>().AddClubDefaults()` (correlation id + standard resilience, no retries of unsafe methods); a client used by singletons is a named client read through `IHttpClientFactory` (`MercadoPagoClient`) |
| Billing → members state | Billing publishes `Members.Public` events (`IBillingEvent`: `SubscriptionActivated`…`SubscriptionCancelled`, with `occurredAt` + `sequence`); `BillingEventsHandler` applies them in order and `BusinessEntitlementSync` publishes `BusinessEntitlementChanged` when `businessPlanUntil` changes (catalog keeps it on the business) |
| Mercado Pago | `IMercadoPagoGateway` (billing): `MercadoPagoClient` (Live, `MERCADOPAGO_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET`) or `FakeMercadoPagoGateway` (`MercadoPago:Mode = Fake`); failures are 503 `payments_unavailable`. Webhook and local checkout both go through `WebhookIntake` (stored in `billingEvents` + outbox; the handler re-reads Mercado Pago); a webhook is deduplicated by a hash of what its signature covers (`data.id`, `x-request-id`, `ts`; `WebhookSignature.TryVerify`), never by the unsigned body. Checkout re-checks the member after creating the preapproval and cancels it when the account was deleted meanwhile |
| Images | `Infrastructure/Media/IImageStorage`: `CloudinaryImageStorage` (`CLOUDINARY_URL`, folder `clublibertador/{DEPLOYMENT_ENVIRONMENT}`) or `LocalImageStorage` (`Media:Mode = Local`); the browser uploads directly with a signed `UploadTicket` (Cloudinary: `overwrite=false` signed, so a ticket never replaces a stored image) and the API confirms against `ImageRules` (jpg/png/webp, ≤ 5 MB, ≥ 800 px wide, 16:9 ± 2%); tickets stay in `imageUploads` until the `catalog-uploads` retention job deleted the image nobody confirmed; failures are 503 `image_storage_unavailable` |
| Multipart upload route | `.AcceptsMultipartUpload(maxBytes)`: the only way past the request guard's JSON-only 1 MB rule (routing also raises Kestrel's body limit for that route) |
| Promotion visibility | `PromotionDocument.IsVisible` / `PromotionsRepository.VisibleFilter` (active, not expired, business not suspended, owner's business plan running): the single rule for the feed, the detail and `IBusinessDirectory.GetVisiblePromotionAsync`; business, category and entitlement changes rewrite the promotion's denormalized `business` in their transaction |
| Admin catalog (spec 16) | `Modules/Catalog/Features/Admin`: admin services call the owner services with `PromotionEditor.Admin` / `BusinessesService.UpdateProfileAsync` (no owner filter, suspended businesses editable; admin writes set `lastEditedByAdmin`); suspend/activate change the business, `business.suspended` on its promotions and the outbox (`BusinessSuspended`/`BusinessActivated` in `Catalog.Public`) in one transaction; every admin write is logged by `CatalogAudit` (`Audit` category, ids only) |
| Timestamps returned by a write | `StoredTime.UtcNow(timeProvider)` / `StoredTime.Truncate(...)` (millisecond precision, as BSON stores them), so create/update responses equal a later read |
| Live credential (spec 17) | `Modules/Redemption/Features/Credentials`: `CredentialsService` (policy `Entitled`, rate limit `credentials` 12/min per member) issues `v1.{jti}.{expUnix}.{sig}` tokens (`CredentialTokenCodec`, HMAC-SHA256 truncated to 16 bytes, `CREDENTIAL_SIGNING_KEY` + `_PREVIOUS`, constant-time) valid 45 s and renewed every 25 s, and two words from the embedded lists in `Words/` unique among unexpired credentials (`credentials`, TTL 10 min). Spec 18 verifies and consumes once through `ICredentialVerifier` (`ConsumeTokenAsync`, `ConsumeWordsAsync`: one atomic update outside any transaction; `Invalid`/`Expired`/`Used`/`Ambiguous`) |
| Counter devices (spec 18) | `Modules/Redemption/Features/Devices`: the owner (`Business`) creates one-time pairing codes (`XXXX-XXXX`, Crockford base32, SHA-256 only, 10 min, single use; `device-pairing-codes` 10/hour) and lists/revokes devices under `/businesses/me/devices`; `POST /api/v1/devices` (anonymous, `sensitive`, `Origin`) pairs and sets `__Host-cl_device` (HttpOnly, Secure, `SameSite=Strict`, `Path=/`, 1 year; only its SHA-256 is stored, ≤ 20 devices per business). Scheme + policy `CounterDevice` (`CounterDeviceAuth`): unknown/revoked cookie → 401 `device_not_paired` (cookie cleared, via `AuthChallenge`), hidden business → 403 `business_not_visible` (`AccessFailureReason`); endpoints bind `CounterDevice`; the device's subject `device:{id}` partitions rate limits; `lastSeenAt` written at most hourly; `BusinessSuspended` revokes all (outbox handler); revoked devices TTL 90 days |
| Redemption (specs 18, 21) | `POST /api/v1/redemptions` (`CounterDevice`, `redemptions` 30/min per device, `Origin`): `RedemptionsService` consumes the credential first (outside the transaction), then entitlement (`IMemberDirectory`), the device business's visible promotion, then one transaction: limit claim (`redemptionClaims`, `_id` = SHA-256 of promotion + member [+ business date], TTL), the redemption with name snapshots, `RedemptionRecorded`. Word lockouts via `IRateLimiter.TryReserveAsync`/`ReleaseAsync` (`word-failures-device` 5 / `word-failures-business` 20 per 10-minute window: each two-word attempt takes a permit in both, atomically and before the words are looked up, and gives it back unless the words were wrong, so parallel guesses can't exceed the limits → 429 `device_locked` + `Retry-After`, `TooManyRequestsException`); `redemption_limit_reached` carries `detail.limit` (`ApiException.Detail`) |
| Redemption insights (spec 19) | `Features/Insights/InsightsQueries`: `GET /businesses/me/analytics` (counts only; days from `BusinessTime`, `$dateToString` in `America/Argentina/Buenos_Aires`, zero-filled 30 days; views from `IBusinessDirectory.GetCurrentPromotionAsync`), `GET /admin/redemptions` (+ `/export`: CSV `;`, BOM, formula-escaped, ≤ 10,000 rows, `redemptions-export` 5/min) and `GET /admin/stats/redemptions` |
| Small whole lists | `ApiResponse.List(items)` (`contentItemCount` = items), never `ApiResponse.Of(list)` (always 1) |
| Preferences (spec 20) | `Modules/Members/Features/Preferences`: `GET`/`PUT /api/v1/users/me/preferences` (policy `Member`; `SYSTEM|LIGHT|DARK`, `NORMAL|LARGE`, ≤ 10 distinct favorite category ids, `notifyNewPromotions`; defaults until saved) on `members.preferences`; `Members.Public.IMemberAudience.FindNotifiableAsync` (entitled now via `EntitlementRule` filters, favorite + flag, no deletion requested, paged by `publicId`, index `favoriteCategoryIds_notifyNewPromotions_publicId`) |
| Web push (spec 20, notifications module) | `Modules/Notifications/Features/Push`: `GET /api/v1/push/public-key` (anonymous), `POST`/`DELETE /api/v1/users/me/push-subscriptions` (`Member`, `push-subscriptions` 10/hour; upsert by endpoint reassigns it to the caller; https + host allowlist `fcm.googleapis.com`, `updates.push.services.mozilla.com`, `*.push.apple.com`, `*.notify.windows.com`; ≤ 10 per member). `WebPushSender` (typed client, no correlation id to third parties) implements RFC 8291 `aes128gcm` + RFC 8292 VAPID ES256 on .NET crypto (no package); `VapidKeyProvider` reads `VAPID_*` (public key set ⇒ the private key must match, else startup fails; unset ⇒ push off, 503 `push_unavailable`). `PromotionPublishedHandler` (outbox) pages the audience, logs one notification per member per business day (`notificationLog` unique `memberId_day`, TTL 30 days), sends at most 50/s (`IPushThrottle`), deletes on 404/410 and after 5 failures; metric `club_api.notifications.push{outcome}`; tests replace `IPushSender` with `factory.Push` (`InMemoryPushServices`) |

Middleware order (`UseClubPipeline`): correlation id → security headers → origin secret → exception handler → request guard → authentication → authorization → rate limiting → endpoints. Unknown `/api` routes answer 401 (anonymous) or 404 envelope (authenticated).

### Local development substitutes (DEC-010)

`DevAuth:Enabled` (Development only) replaces Auth0: `/api/dev-auth/{sign-up,sign-in,session,sign-out}` (anonymous, `sensitive` rate limit except the silent renewal `session`, which has its own `dev-auth-session` 60 per minute per IP, `Origin` check, `__Host-club-dev-session` cookie, 7 days) issue RS256 tokens from `club-libertador-dev-idp` (key persisted in `devAuthKeys`, accounts in `devIdentities`) with the Auth0 Action's claims, email-verified and MFA-satisfied, and JwtBearer validates that issuer instead of Auth0. `DevIdentityAdmin` replaces the Auth0 Management client (delete removes the identity and its sessions). The seed creates the demo accounts (`admin`, `socio`, `comercio`, `premium`, `nuevo` `@club.local`, password `DevAuth:DemoPassword`): socio CUSTOMER, comercio BUSINESS and premium PREMIUM with an active subscription in the fake Mercado Pago and a business each (comercio, premium), nuevo without plan, admin an admin. With `Seed:OnStartup` (Development + DevAuth, set in `appsettings.Development.json`) the seed runs at startup after indexes and migrations, so they work right after `dotnet run`.

`MercadoPago:Mode = Fake` replaces Mercado Pago: checkout returns `{APP_PUBLIC_URL}/dev/checkout/{id}` (records in `devMercadoPagoPreapprovals`), and the web's local checkout page calls `/api/dev/mercado-pago/preapprovals/{id}` (GET, `/authorize`, `/reject`; the member's own checkout only), which run the same intake as a verified webhook. `Media:Mode = Local` replaces Cloudinary: upload tickets point to `/api/dev/media/upload` (policy `Business`, multipart with the ticket's fields and `file`, HMAC-signed by a per-process key for 10 minutes, magic-bytes check, over 5 MB → 413), files live in `services/club-api/.local-media/` (git-ignored, `Media:LocalRoot`) and are served anonymously at `/api/dev/media/{storageId}` with their content type and `nosniff`. The seed's `promotions` contributor gives every seeded business an active promotion with a generated placeholder PNG, and the `redemptions` contributor gives each two counter devices ("Caja 1", "Caja 2"; their cookies are never issued) and 200 redemptions spread over the last 60 days (three per business in the last hours), so analytics and the admin report have data. Without `CREDENTIAL_SIGNING_KEY` (Development only; any other environment fails at startup) the credential key is generated once and kept in `devCredentialKeys`, with a startup warning; likewise without `VAPID_PUBLIC_KEY` a VAPID pair is generated once and kept in `devVapidKeys` (outside Development push stays off until the keys are set). `ApiFactory` sets a VAPID pair generated per test run outside Development.

**Pairing a counter device locally:** the device credential is an HttpOnly cookie set by the browser that pairs, so the seed can't hand one out. Sign in as `comercio@club.local` at `http://localhost:5173`, open `/comercio/dispositivos` → "Vincular un celular" (`POST /api/v1/businesses/me/devices/pairing-codes`), then, in another browser profile or a private window (the counter "phone"), open `/mostrador/vincular` and type the code and a name (`POST /api/v1/devices`, `Origin: http://localhost:5173`). Browsers accept `Secure` cookies on `http://localhost`. Scan or open a member's `/r/{token}` link (sign in as `socio@club.local` in a third profile for the live credential) or type the two words on `/mostrador`.

Tests: `DevAuthApiFactory` (local, fake Mercado Pago, local image storage in its own directory), `LocalStartupApiFactory` (startup seed); `ApiFactory.WithEnvironment(...)` for environment-dependent behavior; every other factory replaces Mercado Pago with `factory.MercadoPago` (`InMemoryMercadoPago`) and the image storage with `factory.Images` (`InMemoryImageStorage`) and signs webhooks with `WebhookSignature.Sign(…, ApiFactory.WebhookSecret, …)`. Outside Development `ApiFactory` sets `Origin:SharedSecret` (the app won't start without it) and its clients send it as `X-Origin-Secret`, like the edge.

## Request Flow

```
Endpoint  (Modules/{Module}/Features/{Feature}/{Feature}Endpoints.cs — route group, policy, validation filter, status mapping)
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

`Program.cs` only composes; each block registers itself:

```csharp
builder.Host.UseDefaultServiceProvider(o => { o.ValidateScopes = true; o.ValidateOnBuild = true; });
builder.WebHost.ConfigureKestrel(k => { k.AddServerHeader = false; k.Limits.MaxRequestBodySize = RequestGuardMiddleware.MaxBodyBytes; });

builder.Services
    .AddClubHttp(builder.Configuration)          // JSON defaults, exception handler, origin options, TimeProvider, BusinessTime
    .AddClubOpenApi()
    .AddClubAuth(builder.Configuration)          // Auth0 JWT (RS256, 30 s skew), fallback policy, ICurrentUser
    .AddClubMongo(builder.Configuration)         // IMongoClient singleton, conventions, unit of work, indexes + migrations at startup
    .AddClubJobs().AddClubOutbox()
    .AddClubRateLimiting(builder.Configuration)
    .AddClubHealth().AddClubTelemetry(builder.Configuration);
builder.Services.AddMembersModule(builder.Configuration);   // … one call per module

var app = builder.Build();
app.UseClubPipeline();
app.MapHealthEndpoints();
app.MapClubOpenApi();
app.MapMembersEndpoints();                                   // … one call per module
app.MapApiFallback();

public partial class Program;                                // for WebApplicationFactory<Program>
```

Authorization comes from the member's entitlements loaded per request (spec 07), not from token scopes; module policies are added with `AddAuthorizationBuilder()` in the module's `Add{Module}Module`.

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

## Common Issues

| Symptom | Cause | Fix |
|---|---|---|
| Integration tests fail to start | Docker isn't running (Testcontainers) and `MONGO_TEST_URI` isn't set | Start Docker, or set `MONGO_TEST_URI` to a MongoDB replica set (`mongodb://localhost:27017/?directConnection=true`) |
| `OpenApiContractTests` fails | The generated contract differs from `openapi/v1.json` | Review the API change, then `UPDATE_CONTRACT=1 dotnet test --filter OpenApiContractTests` |
| Startup fails with `OptionsValidationException` | A required setting is missing (`Mongo:ConnectionString` with a database, `Auth0:Domain`, `Auth0:Audience`; outside Development also `ORIGIN_SHARED_SECRET`) | Set it in `appsettings.Development.json`, user secrets or the environment |
| Startup fails with "Local development substitutes … on a deployed container" | `ORIGIN_SHARED_SECRET` is set, or `DEPLOYMENT_ENVIRONMENT` isn't `local`, while `appsettings.Development.json` enables the substitutes | Locally unset them (or set `DEPLOYMENT_ENVIRONMENT=local`); a deployed container never runs in `Development` |
| `GuidSerializer` errors with driver 3.x | No Guid representation registered | Register `GuidSerializer(GuidRepresentation.Standard)` once at startup |
