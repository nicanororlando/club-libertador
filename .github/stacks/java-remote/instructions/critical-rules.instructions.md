---
applyTo: "<component-path>/**"
---

# Instructions - Critical Rules (Java Remote)

## 🚨 MANDATORY RULES - NEVER VIOLATE THESE

### 1. Framework Version Compatibility
**ALWAYS verify versions before using a language feature or library API.**

- Check `build.gradle`, any version catalog (`gradle/libs.versions.toml`), and the Spring Boot BOM for the installed versions
- DO NOT use Java, Spring Boot, Spring Security, Reactor, Resilience4j, or springdoc APIs the installed versions don't support
- When unsure, read the library sources or Javadoc in the Gradle cache rather than relying on memory of older versions

### 2. Reactive Pipeline
**NEVER block a Reactor thread.**

- ✅ **DO** return `Mono`/`Flux` through every layer: router → handler → service → client
- ✅ **DO** use `Mono.zip` / `Flux.merge` for independent downstream calls, and `flatMap` for dependent ones
- ✅ **DO** wrap an unavoidable blocking library in `Mono.fromCallable(...).subscribeOn(Schedulers.boundedElastic())`, and document why
- ❌ **NEVER** call `.block()`, `.blockFirst()`, `.toFuture().get()`, or `Thread.sleep` in request-handling code
- ❌ **NEVER** call `.subscribe()` inside a handler or service; return the publisher so errors and cancellation propagate
- ❌ **NEVER** use `ThreadLocal` for request state; use the Reactor `Context` (or Micrometer context propagation) instead
- Blocking a Netty event-loop thread starves every concurrent request

### 3. Security - Authentication & Authorization
**Every route requires authentication, and every data access is authorized.**

- ✅ **ALWAYS** configure security in one `SecurityWebFilterChain`: `anyExchange().authenticated()` by default, with an explicit allowlist (health and readiness probes only)
- ✅ **ALWAYS** resolve the caller's identity at the start of each handler chain through the shared `IdentityService` (backed by `ReactiveSecurityContextHolder`), never from request headers, query parameters, or the body
- ✅ **ALWAYS** check authorization before calling downstream: required scopes or roles for the route, **and** that the caller may access the specific resource (ownership, tenant, or relationship). Return `403` without calling downstream when the check fails
- ✅ **ALWAYS** validate path variables, query parameters, and bodies (Jakarta Validation plus explicit checks); reject unknown or oversized input with `400`
- ✅ **ALWAYS** keep consumer profiles separate (for example `internal` and `external`), with their own rules; never let an external token reach an internal-only route
- ✅ **ALWAYS** set identity and tenant headers sent downstream (for example the active tenant id) from the validated session or token, and strip any client-supplied copy of them
- ❌ **NEVER** forward the caller's token to a service that isn't a trusted, internal downstream. Use client-credentials tokens for service-to-service calls that aren't on the user's behalf
- ❌ **NEVER** add an unauthenticated route, disable CSRF or CORS protections, or widen CORS beyond an explicit origin allowlist without a documented decision

### 4. Dates and Timestamps
**Use UTC with an explicit offset for every new timestamp.**

- Use `Instant` or `OffsetDateTime` (UTC) for timestamps and `LocalDate` for calendar dates; serialize as ISO 8601
- ❌ **NEVER** use `java.util.Date`, or `LocalDateTime` for new timestamps
- Inject a `Clock` instead of calling `Instant.now()` directly, so tests can control time
- **Exception:** DTOs that mirror a downstream service that sends timezone-less values may keep `LocalDateTime` to represent the source faithfully. Don't change them without an explicit request

### 5. Downstream Resilience
**Every downstream call is bounded, isolated, and mapped.**

- ✅ **ALWAYS** give every `WebClient` call a timeout (Reactor Netty `responseTimeout` on the client plus `.timeout(...)` on the publisher) and a per-downstream Resilience4j circuit breaker
- ✅ **ALWAYS** map downstream failures to domain exceptions in the client (`DownstreamUnavailableException`, not-found as `Mono.empty()`), so handlers never see `WebClientResponseException`
- ✅ Retry only idempotent calls (`GET`, `PUT`, `DELETE`), with a small bounded `Retry.backoff(...)` and jitter, and never retry `4xx`
- ✅ Degrade gracefully for optional data in aggregated responses: return the main content and omit or flag the missing part, instead of failing the whole response
- ❌ **NEVER** create a `WebClient` per request or bypass the injected `WebClient.Builder`

### 6. Code Organization
**Organize by feature (vertical slices), not by technical layer.**

- Each feature package holds its `handler/`, `service/`, `client/`, `model/`, and `mapper/`
- Routers live in `routes/`; shared infrastructure lives in `config/`, `security/`, and `common/`
- Business logic goes in services, not handlers; HTTP details for a downstream go in its client, not the service
- Follow the structure already used by the package you're editing

### 7. Logging, Errors & Secrets
**Log with context, return client-safe errors, and keep secrets and personal data out of code and logs.**

> **Scope:** this is the standard for new and newly changed code. Align existing code only when you're already changing it for another reason, and never copy a legacy pattern into new code.

- ✅ **DO** use SLF4J `{}` placeholders and label each value as `key={}` so it's searchable: `LOG.warn("Downstream rejected request, service={} status={}", "orders", status)`. Placeholders are positional; named placeholders such as `{orderId}` are not supported
- ✅ **DO** pass the exception as the **last** argument so the stack trace is logged
- ✅ **DO** propagate a correlation/trace id to downstream calls and include it in logs (MDC via context propagation)
- ✅ **DO** log opaque identifiers (ids, codes), not names, emails, addresses, tax ids, or other personal data, and never full request or response bodies
- ❌ **NEVER** log tokens, `Authorization` headers, cookies, API keys, or credentials
- ❌ **NEVER** build log messages with `+`, or use `System.out` / `printStackTrace()`
- ❌ **NEVER** return exception messages, stack traces, downstream URLs, or downstream payloads to callers; `5xx` descriptions stay generic
- ❌ **NEVER** hard-code secrets in source, tests, or `application*.yml`; reference environment variables or a secret store (`${ORDERS_CLIENT_SECRET}`)

### 8. Caching
**Cache only what is safe to share.**

- Cache shared reference data (lookups, configuration), with an explicit TTL per cache
- ❌ **NEVER** cache user-specific or authorization-dependent data under a key that doesn't include the user or tenant; when in doubt, don't cache
- ❌ **NEVER** cache authorization decisions longer than the token's lifetime
- Cache misses and cache outages must fall back to the downstream call, not fail the request

### 9. Resources & Strings
- Use try-with-resources for `AutoCloseable` resources; in reactive code use `Flux.using(...)` / `Mono.using(...)`
- Use `StringBuilder` for concatenation in loops; `String.format` or text blocks for one-off formatting
