# API Spec: Plans and Landing

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Success | Errors |
|---|---|---|---|
| `GET /api/v1/plans` | anonymous (registered in `AnonymousEndpoints.cs`: public pricing), rate `default` per IP | 200 `PlanResponse[]` (active, by `sortOrder`), `Cache-Control: public, max-age=300` | 429 `rate_limited` |

`PlanResponse`: `{ code, displayName, priceArs, currency, freeMonths, features[], highlighted }`.
