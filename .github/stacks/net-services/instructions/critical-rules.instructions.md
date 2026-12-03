---
applyTo: "<component-path>/**"
---

# Instructions - Critical Rules (.NET Service)

## 🚨 MANDATORY RULES - NEVER VIOLATE THESE

### 1. Framework Version Compatibility
**ALWAYS verify versions before using a language feature or library API.**

- Check `TargetFramework` in the `.csproj` files, `global.json`, and `Directory.Packages.props`
- DO NOT use C#, ASP.NET Core, MongoDB driver, or library APIs the installed versions don't support (check the `TargetFramework` before using newer APIs)
- When unsure, check the package's XML docs or source rather than relying on memory of older versions

### 2. Async All the Way
**NEVER block on asynchronous code.**

- ✅ **DO** use `async`/`await` from endpoint to repository, and accept a `CancellationToken` in every async method, passing it to the driver and `HttpClient` calls
- ❌ **NEVER** use `.Result`, `.Wait()`, `GetAwaiter().GetResult()`, or `Task.Run` to wrap synchronous I/O in request code
- ❌ **NEVER** write `async void` (except event handlers), or fire-and-forget a `Task`; use a hosted background service or a queue for background work
- `ConfigureAwait(false)` is not needed in ASP.NET Core application code
- Blocking on async code starves the thread pool and causes deadlocks under load

### 3. Security - Authentication & Authorization
**Every endpoint requires an authenticated caller, and every data access is authorized.**

- ✅ **ALWAYS** keep the fallback authorization policy that requires an authenticated user; only health and readiness endpoints call `AllowAnonymous()`
- ✅ **ALWAYS** put a named policy (scope or role) on every route group with `RequireAuthorization(...)`
- ✅ **ALWAYS** enforce resource-level authorization in the service: filter queries by owner or tenant (`OwnerId == user.Id`), and return `404` for resources the caller doesn't own, so their existence isn't revealed
- ✅ **ALWAYS** take the caller's identity from the validated token (`ICurrentUser`), never from headers, the query string, or the body
- ✅ **ALWAYS** validate every request (FluentValidation endpoint filter), with maximum lengths and allowed values, before it reaches the service
- ❌ **NEVER** build MongoDB filters from strings or raw JSON supplied by callers, use `$where` or server-side JavaScript, or pass unescaped user input to `$regex` (`Regex.Escape` it, and anchor or limit it)
- ❌ **NEVER** bind request bodies directly to persistence documents (over-posting); map explicit request models to documents
- ❌ **NEVER** disable token validation parameters (issuer, audience, lifetime, signing key) or accept unsigned tokens

### 4. Dates and Timestamps
**Use UTC everywhere, and get the time from `TimeProvider`.**

- API models use `DateTimeOffset` (UTC) for timestamps and `DateOnly` for calendar dates, serialized as ISO 8601
- MongoDB documents store timestamps as `DateTime` with `DateTimeKind.Utc` (BSON date). Don't store `DateTimeOffset` in documents without an explicit serializer; by default it's stored as an array and can't be sorted or range-queried naturally
- ❌ **NEVER** call `DateTime.Now` / `DateTime.UtcNow` / `DateTimeOffset.UtcNow` in business logic; inject `TimeProvider` and use `GetUtcNow()`, so tests can control time
- Convert to local time only at the presentation layer (the frontend), never in the service

### 5. MongoDB
**Queries are typed, bounded, indexed, and concurrency-safe.**

- ✅ **ALWAYS** register `IMongoClient` as a **singleton** and resolve collections from `IMongoDatabase`; one repository per aggregate
- ✅ **ALWAYS** create an index for every filter and sort a query uses (in the index initializer under `Infrastructure/Mongo`), and check the query plan for new queries (`explain`) before merging
- ✅ **ALWAYS** bound reads: paginate with `Skip`/`Limit` and a deterministic sort that ends on a unique field; never `ToListAsync()` on an unbounded query
- ✅ **ALWAYS** project to the fields you need for list endpoints
- ✅ **ALWAYS** use optimistic concurrency for updates that can race: a `Version` field in the filter and `$inc` on update; zero modified documents → `409`
- ✅ **ALWAYS** use atomic update operators (`$set`, `$inc`, `$push`) instead of read-modify-replace when only some fields change
- ✅ Register `GuidSerializer(GuidRepresentation.Standard)` once at startup (driver 3.x requires an explicit Guid representation)
- ✅ Evolve the schema safely: `[BsonIgnoreExtraElements]` on documents, new fields nullable or defaulted, and a migration for renames or type changes. Never rename a stored field in code alone
- ✅ Use transactions only when several documents must change together, and keep them short
- ❌ **NEVER** expose `ObjectId` / `_id` in the API; use a separate public id

### 6. Outbound HTTP & Resilience
- ✅ **ALWAYS** use typed clients registered with `AddHttpClient<TClient>()` and `AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods())` (timeouts, retries for transient failures on safe methods only, circuit breaker); a test proves a failed `POST` is not replayed
- ✅ **ALWAYS** map other services' failures inside the typed client to domain results or exceptions (`DependencyUnavailableException` → `503`), so endpoints never handle `HttpRequestException` directly
- ✅ Propagate the correlation id; use client-credentials tokens for service-to-service calls, and forward a user's token only to trusted internal services
- ❌ **NEVER** create `HttpClient` instances manually, or retry non-idempotent requests without an idempotency key

### 7. Dependency Injection & Configuration
- ✅ Keep `ValidateScopes` and `ValidateOnBuild` on, so captive dependencies (a singleton holding a scoped service) fail at startup
- ✅ Bind settings with the options pattern and `ValidateOnStart()`, so missing configuration fails at startup rather than on the first request
- ✅ Register each feature in its own `AddXxxFeature()` extension; keep `Program.cs` a short composition root
- ❌ **NEVER** resolve services with `IServiceProvider.GetService` inside business code (service locator); inject them

### 8. Code Organization
**Organize by feature (vertical slices), not by technical layer.**

- Each feature folder holds its endpoints, service, repository, validator, registration, and models
- Endpoints stay thin: bind, authorize, validate, call the service, map the result. Business rules live in services; query details live in repositories
- Shared infrastructure goes in `Infrastructure/`; shared contracts and helpers go in `Common/`
- Follow the structure already used in the feature you're editing

### 9. Logging, Errors & Secrets
**Log with structure, return client-safe errors, and keep secrets and personal data out of code and logs.**

> **Scope:** this is the standard for new and newly changed code. Align existing code only when you're already changing it for another reason, and never copy a legacy pattern into new code.

- ✅ **DO** use message templates with **named** placeholders: `logger.LogWarning("Order update conflict, OrderId={OrderId} Version={Version}", orderId, version)`. Never interpolate (`$"..."`) or concatenate inside log calls (analyzer CA2254)
- ✅ **DO** use `[LoggerMessage]` source-generated methods for hot paths
- ✅ **DO** pass the exception as the first argument to `LogError(exception, ...)`
- ✅ **DO** log opaque identifiers, not names, emails, addresses, tax ids, or other personal data, and never full request or response bodies
- ✅ **DO** handle unexpected exceptions in one `IExceptionHandler` that logs them and returns a generic `500` envelope
- ❌ **NEVER** log tokens, `Authorization` headers, connection strings, or credentials
- ❌ **NEVER** return exception messages, stack traces, or MongoDB/server details to callers (no `UseDeveloperExceptionPage` outside Development)
- ❌ **NEVER** commit secrets or connection strings with credentials to `appsettings*.json`, tests, or scripts; use user secrets locally and environment variables or a secret store when deployed

### 10. Caching & Strings
- Cache only shared reference data, with explicit expirations; include the user or tenant in the key for anything user-specific, or don't cache it
- A cache outage must fall back to the database, not fail the request
- Use `StringBuilder` for concatenation in loops; interpolation is fine for one-off strings
