# Alert: outbox-backlog

**Meaning:** domain events are piling up in the outbox (`outbox` collection, dispatched in the background by `OutboxBackgroundService`): a handler gave up in the last hour (metric `club_api.outbox.handler_failures`), the dispatch pass itself failed 3+ times in 15 minutes (`Outbox dispatch pass failed`), or handlers retried 50+ times in 15 minutes (`Outbox handler failed, will retry`). Events drive Mercado Pago webhook processing (subscription activation and payments), account deletion, new-promotion pushes and device revocation on suspension, so a backlog means paid members waiting for access. Severity: page.

**Dashboard:** `club-api (<env>)` → "Outbox handler failures by event"; logs `{service_name="club-api"} |= "Outbox"` (message ids, event types, handler names, attempts).

There is no direct backlog gauge yet (pending messages, age of the oldest): the alert uses failures and retries as proxies. Measure the backlog in the database: `db.outbox.countDocuments({ completedAt: null, failedAt: null })` and the oldest due message, `db.outbox.find({ completedAt: null, failedAt: null }).sort({ nextAttemptAt: 1 }).limit(1)` (compare `occurredAt` with now).

## First checks

1. Which event type? `Type=` in the logs: `MemberDeletionRequested` → also [account-deletion-failures](account-deletion-failures.md); billing events → [mercadopago-api-errors](mercadopago-api-errors.md) (the handler re-reads Mercado Pago); `PromotionPublished` → [push-send-failures](push-send-failures.md).
2. `Outbox dispatch pass failed` → MongoDB (transactions need the replica set; Atlas status), or the job lock (`Outbox job lock lost` warnings when replicas compete).
3. Did a release change an event payload? Handlers failing right after a deploy marker → roll back.

## Mitigation

- Dependency outage: handlers retry with exponential backoff (up to 5 minutes, 10 attempts); after the fix they catch up on their own.
- Given-up messages: re-queue them after the fix as in [`services/club-api/docs/runbooks/account-deletion.md`](../../services/club-api/docs/runbooks/account-deletion.md) › Recover (same fields for any handler).
- Regression → [rollback](rollback.md); sustained load → more replicas (the dispatcher runs under a job lock, one pass at a time).
