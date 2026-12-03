# Playbook: Modular Monolith (default)

One deployable application split into **modules**, one per bounded context (for example `orders`, `billing`, `catalog`). Each module owns its code and data and exposes a small public interface. You get the operational simplicity of a monolith and boundaries that make later extraction into services cheap.

## Shape

```
Client → [ Module A | Module B | Module C ] (one process, one deployment)
              │           │           │
          schema A    schema B    schema C   (one database server, separate schemas or collections per module)
```

## Layout

The application lives in `apps/api/` (or `services/<name>/`), with a separate frontend in `apps/web/` if there is one. Inside it, one folder per module, using the stack's convention (for example `src/modules/<module>/` or `Features/<Module>/`). Each module has:

- `public` API: the only types and functions other modules may use (a facade, an interface, or published events)
- `internal` implementation: endpoints, services, repositories, models
- its own data: tables, schema, or collections that only this module reads and writes

## Rules

- ❌ **NEVER** import another module's internals; call its public API or react to its events
- ❌ **NEVER** read or write another module's tables or collections, and never join across module schemas
- ✅ Cross-module calls are in-process but go through the public interface, as if over a network: no shared mutable state, explicit DTOs
- ✅ Prefer in-process domain events for side effects in other modules (for example `OrderPlaced` → billing), so modules don't call each other in both directions
- ✅ Shared code is limited to technical building blocks (logging, the API envelope, auth helpers) in a `shared`/`common` module with no business logic
- ✅ Enforce boundaries automatically where the stack allows (architecture tests such as ArchUnit or NetArchTest, lint import rules, or separate projects per module)
- New modules need an entry in `architecture.md` (Components → modules) and, if they change boundaries, an ADR

## Module contract

Every module, now or later, provides the same parts, so adding one is mechanical:

| Part | Purpose |
|---|---|
| A permission area (`{area}:read\|write\|delete`) with role defaults | Sensitive modules aren't visible to every role (`security.md` A01) |
| A public interface | The only cross-module surface |
| A lifecycle: export, purge, retention per tenant | Tenant offboarding and data-protection requests |
| Support access declared per endpoint (default deny) | Privileged access (`security.md`) |
| Reactions to other modules through domain events in an outbox (same transaction, idempotent handlers) | No call chains or bidirectional calls |
| A navigation entry and a lazy route chunk within the bundle budget (when there is a web app) | The client grows without slowing the first load |
| An optional AI agent with a closed tool list and evals | `ai.md` › Agent safety |

Architecture tests fail when a module misses a part.

## Testing focus

Unit tests per module, integration tests per module over HTTP with a real database, and boundary tests that fail when a module reaches into another's internals.

## Instruction scoping

One stack profile applies to the whole application. Module rules live in `core.instructions.md` (Architecture); module-specific notes go into `architecture.md`, not into new instruction files.

## Evolution

Extract a module into a service (see [microservices.md](microservices.md)) only when there is evidence: independent scaling, an independent release cadence, or a separate owning team. Because the module already owns its data and public API, extraction means moving the code, replacing in-process calls with HTTP or events, and splitting the schema into its own database.

## Anti-patterns

- A `shared` module that accumulates business logic
- Bidirectional synchronous calls between modules (a hidden cycle)
- Reporting queries that join across module schemas (build a read model fed by events instead)
