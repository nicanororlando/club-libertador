# Alert: api-latency-p95

**Meaning:** the p95 latency of all `club-api` requests has been above 500 ms (the SLO in `delivery.md`) for 10 minutes. Severity: ticket.

**Dashboard:** `club-api (<env>)` → "p95 latency by route", "Requests per second", "Running version".

## First checks

1. One route or all of them? One route → its queries (missing index, unbounded list); all routes → capacity or the database.
2. Replicas: Azure Portal → `club-api-prod` → Metrics (CPU, memory, replica count). At `api_max_replicas` with high CPU → scale (PR to `infra/envs/prod/prod.auto.tfvars`).
3. Cold starts: prod keeps 1 replica minimum; n2a scales to zero, so n2a latency after idle periods is expected (its alerts are paused).
4. Atlas: Performance Advisor / slow query log; M0 throughput limits.
5. A recent deploy marker → compare with the previous version; [rollback](rollback.md) if it regressed.

## Mitigation

Add the missing index (migration, expand-only), cache reference data, or scale per `delivery.md` › Progressive scaling. Confirm with k6 on n2a (`automation/perf`) before closing.
