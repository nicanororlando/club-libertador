# Playbook: Microservices (with BFF / Remote)

Independently deployable services, each owning its data, behind a **Backend-for-Frontend** (BFF, also called a "remote") per client. The `java-remote` and `net-services` stack profiles implement this pattern: a reactive Java BFF that authenticates, orchestrates, and maps, in front of .NET services that own their MongoDB data. Other stacks can fill either role.

## Shape

```
Frontend(s) → BFF / remote (auth, orchestration, mapping, resilience, no database)
                 ├─→ service A (owns data A) ──→ DB A
                 ├─→ service B (owns data B) ──→ DB B
                 └─→ (events) ──→ broker ──→ consumers   (optional, see event-driven.md)
```

## Layout

- **Single repo:** `apps/<frontend>/`, `apps/<name>-remote/`, `services/<name>-svc/`, `packages/contracts/` (OpenAPI documents, event schemas), `automation/`, `infra/`
- **Polyrepo:** one repository per component; the system map in every repo's `architecture.md` lists all repos and their contracts

## Rules

- ✅ **Database per service:** a service's data is reachable only through its API or events; ❌ **NEVER** share a database or collection between services
- ✅ **BFFs own no data:** persistence and business rules on stored data belong to services
- ✅ **Contracts first:** every HTTP API follows [api-conventions.md](api-conventions.md) and publishes an OpenAPI document. Breaking changes need a new major version or a coordinated release of every consumer
- ✅ **Resilience on every call:** timeouts, circuit breakers, bounded retries on idempotent calls only, and graceful degradation for optional data
- ✅ **Security at every hop:** every service validates tokens itself (no "trusted network"); user tokens flow only to trusted internal services; service-to-service calls without a user use client-credentials tokens
- ✅ **Observability:** a correlation id is propagated on every call and in every log line; each service exposes health and readiness endpoints
- ✅ **Independent deployability:** each component has its own build, tests, CI job, and version
- ❌ No distributed transactions; use sagas or outbox + events for cross-service consistency
- ❌ No synchronous call chains deeper than BFF → service → one more service; use events or reconsider the boundaries

## Testing focus

- Per service: unit tests, integration tests with real infrastructure (Testcontainers), and contract tests against its published OpenAPI document
- Per BFF: router and handler tests, client tests against a mock server (timeouts, `5xx`, malformed bodies), and security tests (`401`/`403`)
- End-to-end tests for critical journeys only

## Instruction scoping

Each component gets its stack profile activated with `applyTo` scoped to its folder, for example `services/orders-svc/**`. Rules that span components (contracts, events) stay in the core instructions and in `architecture.md`.

## Evolution

Merge services back together when they always change and deploy together (a "distributed monolith" is worse than a monolith). Split a service when one part needs independent scaling or ownership.

## Anti-patterns

- Services that share a database or a domain library with business logic
- A BFF that persists data or contains business rules on stored data
- Chatty synchronous chains and fan-out without timeouts
- Wrapping a downstream error envelope inside another envelope
