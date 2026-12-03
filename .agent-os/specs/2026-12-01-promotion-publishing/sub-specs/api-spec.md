# API Spec: Promotion Publishing

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/v1/businesses/me/promotion` | `Business` | — | 200 `OwnPromotionResponse` (the `ACTIVE` one, or the most recent `ENDED`) | 404 `promotion_not_found` / `business_not_found` |
| `POST /api/v1/businesses/me/promotion` | `Business` | `{ title, description, expiresAt }` | 201 + `Location` | 400 · 404 `business_not_found` · 409 `promotion_already_active` / `business_suspended` |
| `PUT /api/v1/businesses/me/promotion` | `Business` | same | 200 | 400 · 404 · 409 `business_suspended` / `concurrent_update` |
| `DELETE /api/v1/businesses/me/promotion` | `Business` | — | 204 | 404 · 409 `business_suspended` |
| `POST /api/v1/businesses/me/promotion/image-uploads` | `Business`, rate 10/min | — | 201 `UploadTicket` | 404 · 409 · 503 `image_storage_unavailable` |
| `PUT /api/v1/businesses/me/promotion/image` | `Business` | `{ storageId }` | 200 `{ imageUrl }` | 400 `invalid_image` · 404 · 409 · 503 |

`OwnPromotionResponse`: `{ id, title, description, imageUrl, expiresAt, status, viewCount, createdAt, updatedAt }`.
