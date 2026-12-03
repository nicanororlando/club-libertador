# Playbook: Event-Driven

Components communicate through **events** (facts that happened) and **commands** (requests for work) carried by a broker or queue, instead of, or alongside, synchronous calls. It is usually combined with a modular monolith (in-process events or an outbox) or with microservices (a broker).

## When it fits

Workflows spanning several areas, fan-out to many consumers, long-running or retryable work, integration with external systems, and audit or replay requirements.

## Rules

- ✅ **Event envelope:** every event carries `id` (unique), `type` (`<domain>.<entity>.<past-tense-verb>`, for example `orders.order.placed`), `version` (schema version), `occurredAt` (ISO 8601 UTC), `source` (producing component), `correlationId`, and `data`
- ✅ **Schemas are contracts:** version them in `packages/contracts/` (or the producer's repo); add fields only in a backward-compatible way; a breaking change means a new `version` with both versions published during migration
- ✅ **Transactional outbox:** write the state change and the event in the same transaction, then publish from the outbox. ❌ **NEVER** "save then publish" without an outbox
- ✅ **Idempotent consumers:** deduplicate on event `id`; processing the same event twice must have no extra effect
- ✅ **Retries and dead letters:** bounded retries with backoff, then a dead-letter queue that is monitored and replayable
- ✅ **Ordering:** rely on ordering only within a partition key (for example the aggregate id), never globally
- ✅ Events carry the facts consumers need, not internal models; never personal data that consumers don't need
- ❌ No request/response over the broker when a synchronous call would do; no events used as remote procedure calls

## Testing focus

Producer tests (the outbox is written with the right envelope), consumer tests (idempotency, poison messages, retries), contract tests for event schemas, and integration tests with a real broker in a container.

## Instruction scoping

Event rules apply wherever events are produced or consumed. `sync-instructions` adds an `events` section to `architecture.md`, and the stack profiles' critical rules reference this playbook.

## Anti-patterns

- Dual writes (database + broker) without an outbox
- Consumers that assume exactly-once delivery
- A single "god topic" carrying unrelated event types
