# API Spec: Admin Catalog Moderation

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Body / query | Success | Errors |
|---|---|---|---|
| `GET /api/v1/admin/businesses` | `offset`, `limit` ≤ 100, `status?`, `q?` (name prefix), sort `-createdAt`/`name` | 200 paged `AdminBusinessResponse` | 400 |
| `GET /api/v1/admin/businesses/{businessId}` | — | 200 | 404 `business_not_found` |
| `PUT /api/v1/admin/businesses/{businessId}` | `BusinessRequest` | 200 | 400 · 404 · 409 `concurrent_update` |
| `POST /api/v1/admin/businesses/{businessId}/suspend` | `{ reason ≤ 200 }` | 200 | 400 · 404 · 409 `business_already_suspended` |
| `POST /api/v1/admin/businesses/{businessId}/activate` | — | 200 | 404 · 409 `business_already_active` |
| `GET /api/v1/admin/promotions` | `offset`, `limit` ≤ 100, `status?`, `businessId?`, sort `-createdAt` | 200 paged `AdminPromotionResponse` | 400 |
| `POST /api/v1/admin/promotions` | `{ businessId, title, description, expiresAt }` | 201 + `Location` | 400 · 404 `business_not_found` · 409 `promotion_already_active` / `business_suspended` |
| `PUT /api/v1/admin/promotions/{promotionId}` | `{ title, description, expiresAt }` | 200 | 400 · 404 · 409 |
| `DELETE /api/v1/admin/promotions/{promotionId}` | — | 204 | 404 |
| `POST /api/v1/admin/promotions/{promotionId}/image-uploads` | — | 201 `UploadTicket` | 404 · 503 |
| `PUT /api/v1/admin/promotions/{promotionId}/image` | `{ storageId }` | 200 `{ imageUrl }` | 400 `invalid_image` · 404 · 503 |
| `GET /api/v1/admin/stats/catalog` | — | 200 `{ totalBusinesses, visibleBusinesses, suspendedBusinesses, visiblePromotions }` | — |

Implementation notes (club-api, 2026-12-02):

- `GET /api/v1/admin/promotions/{promotionId}` → 200 `AdminPromotionResponse` · 404 `promotion_not_found` (deleted ones too); it is the `Location` of the create.
- `PUT /admin/promotions/{promotionId}`, `POST .../image-uploads` and `PUT .../image` need a current promotion (active, not expired): an ended one → 409 `promotion_not_active`; they work on a suspended business's promotion (to fix it before reactivating). `DELETE` accepts active or ended ones. Image tickets use the `image-uploads` rate limit.
- `suspend` requires a non-empty `reason` (1–200 after trimming); both status routes answer `AdminBusinessResponse` (with `suspendedReason`, `suspendedAt`). `ownerBusinessPlanUntil` is `9999-12-31T23:59:59.999Z` while a paid subscription runs.
- `status` filter of promotions follows what each item shows: `ACTIVE` = active and not expired, `ENDED` includes active ones past their expiry.
- `OwnPromotionResponse` (owner routes) gains `lastEditedByAdmin`; the owner's own edits clear it.