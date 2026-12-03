# Alert: redemption-verify-latency

**Meaning:** the p95 latency of the redemption verify endpoint (`POST /api/v1/redemptions`: the counter phone verifies the credential and records the redemption) has been above 300 ms for 10 minutes. A member is waiting at the counter while the shop's device verifies the credential. Severity: ticket (same day during opening hours).

**Dashboard:** `club-api (<env>)` → "Redemption verify p95", "Redemptions by result", "Requests per second". The route regex is `redemption_verify_route_regex` in `infra/modules/observability` (anchored, so the admin report routes `/api/v1/admin/redemptions…` don't count); 5xx on the same route → [redemption-errors](redemption-errors.md).

## First checks

1. Only verify, or every route? Every route → [api-latency-p95](api-latency-p95.md).
2. Verify-specific work: credential signature checks (signing key rotation every quarter keeps current + previous — two checks at most), the redemption-limit lookups and the insert. Check indexes on `redemptions` / `redemptionClaims` and Atlas slow queries.
3. Peaks: several counters redeeming at once (evenings, weekends) → replica count and CPU.

## Mitigation

Index or query fix (PR), scale replicas, or roll back a regressing release ([rollback](rollback.md)). The fallback two-word code keeps working if QR verification is slow, but it shares the same endpoint, so fix the latency.
