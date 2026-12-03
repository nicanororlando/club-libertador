# Alert: slo-burn-rate-slow

**Meaning:** `club-api` 5xx responses have consumed the availability error budget at more than 6× the sustainable rate over the last 6 hours (still true over the last 30 minutes): a persistent partial failure, such as one broken route or a flaky dependency. Severity: page (act the same day).

**Dashboard:** `club-api (<env>)` → "5xx ratio", "Requests per second" by status, "p95 latency by route".

## First checks

1. Which routes return 5xx? Grafana Explore: `sum by (http_route) (rate(http_server_request_duration_seconds_count{job="club-api", deployment_environment="prod", http_response_status_code=~"5.."}[30m]))`.
2. Correlate with deploy markers; a regression since a deploy → [rollback](rollback.md) or a fix-forward PR.
3. Dependency errors in logs (`identity_unavailable` → Auth0 Management API; billing errors → Mercado Pago; outbox handler failures panel).
4. Atlas: slow queries or throttling on M0.

## Mitigation

Fix forward with a PR when the cause is clear and contained; otherwise roll back. If a dependency is down, confirm the feature degrades with a clear error envelope instead of 5xx, and open a follow-up.
