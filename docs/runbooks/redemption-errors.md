# Alert: redemption-errors

**Meaning:** more than 1% of `POST /api/v1/redemptions` requests (the counter phone verifying a credential and recording the redemption) answered 5xx over 10 minutes, with at least 3 failures. Members are standing at the counter and the shop can't apply the discount. Business answers (`credential_used`, `credential_expired`, `redemption_limit_reached`, 401 `device_not_paired`, 429 `device_locked`) are not errors and don't count. Severity: page.

**Dashboard:** `club-api (<env>)` → "Credential and redemption 5xx", "Redemptions by result", "Redemption verify p95"; logs in Grafana Explore (`{service_name="club-api"} |= "redemptions"`), by correlation id.

## First checks

1. Every route failing, or only redemptions? Every route → [slo-burn-rate-fast](slo-burn-rate-fast.md).
2. 503 `service_busy` (transactions retried and gave up) → MongoDB pressure: Atlas metrics (connections, operations, throttling on M0/FLEX), "Redemption verify p95", replica CPU. See [redemption-verify-latency](redemption-verify-latency.md).
3. 500 → an exception in `RedemptionsService` (logs by correlation id). A release just went out? Compare with the deploy marker.
4. Credentials failing to verify for everyone (`credential_invalid` spike as well) → the signing key: `CREDENTIAL_SIGNING_KEY` / `_PREVIOUS` in Key Vault; after a quarterly rotation both are accepted, so a mismatch means a revision didn't restart ([redemption-invalid-credentials-spike](redemption-invalid-credentials-spike.md)).

## Mitigation

- Regression → roll back ([rollback](rollback.md)). Database pressure → scale replicas or the Atlas tier ([go-live](go-live.md) › Atlas tier plan).
- Tell affected shops to use the two-word code only if QR scanning is the failing path; both go through the same endpoint, so fix the endpoint first.
