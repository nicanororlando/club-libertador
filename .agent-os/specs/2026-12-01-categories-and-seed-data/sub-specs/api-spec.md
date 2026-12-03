# API Spec: Categories and Seed Data

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/v1/categories` | `Member` | — | 200 `CategoryResponse[]` by `sortOrder`, `Cache-Control: private, max-age=300` | 401 |
| `POST /api/v1/admin/categories` | `Admin` | `{ name, sortOrder }` | 201 + `Location` | 400 · 409 `category_name_taken` |
| `PUT /api/v1/admin/categories/{categoryId}` | `Admin` | `{ name, sortOrder }` | 200 | 400 · 404 `category_not_found` · 409 `category_name_taken` / `concurrent_update` |
| `DELETE /api/v1/admin/categories/{categoryId}` | `Admin` | — | 204 | 404 · 409 `category_in_use` |

`CategoryResponse`: `{ id, name, sortOrder }`. Admin routes also return 401/403/429.
