# API Spec: Business Profile

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/v1/businesses` | `Business` | `BusinessRequest` | 201 `BusinessResponse` + `Location: /api/v1/businesses/me` | 400 (`categoryId` unknown → `invalid_field` on `categoryId`) · 409 `business_already_registered` |
| `GET /api/v1/businesses/me` | `Member` | — | 200 `BusinessResponse` | 404 `business_not_found` |
| `PUT /api/v1/businesses/me` | `Business` | `BusinessRequest` | 200 | 400 · 404 · 409 `business_suspended` / `concurrent_update` |

`BusinessRequest`: `{ name, categoryId, address, phone, hours }`. `BusinessResponse`: `{ id, name, categoryId, categoryName, address, phone, hours, status, visible, createdAt, updatedAt }`. `GET /me` uses `Member` so an owner who lost the plan can still see why the business is hidden (`visible: false`).
