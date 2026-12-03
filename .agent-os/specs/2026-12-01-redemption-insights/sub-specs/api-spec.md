# API Spec: Redemption Insights

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Query | Success | Errors |
|---|---|---|---|---|
| `GET /api/v1/businesses/me/analytics` | `Business` | — | 200 `BusinessAnalytics` | 404 `business_not_found` |
| `GET /api/v1/admin/redemptions` | `Admin` | `offset`, `limit` ≤ 100, `from?`, `to?` (`YYYY-MM-DD`, business days, inclusive, `from ≤ to`, range ≤ 366 days), `businessId?`, sort `-redeemedAt` | 200 paged `AdminRedemptionResponse` | 400 |
| `GET /api/v1/admin/redemptions/export` | `Admin`, rate 5/min | same filters (no paging, ≤ 10,000 rows else 400 `export_too_large`) | 200 `text/csv; charset=utf-8` (BOM, `;` separator for Spanish Excel), attachment `canjes-{from}-{to}.csv` | 400 |
| `GET /api/v1/admin/stats/redemptions` | `Admin` | — | 200 `{ today, last7Days, last30Days }` | — |
