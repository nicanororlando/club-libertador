# API Spec: Promotion Discovery

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Query | Success | Errors |
|---|---|---|---|---|
| `GET /api/v1/promotions` | `Subscriber` | `offset`, `limit` (default 20, max 50), `categoryId?`, `q?` (1–100 chars) | 200 paged `PromotionSummary`, sort `-createdAt, publicId`, exact `total` | 400 · 401 · 403 `subscription_required` |
| `GET /api/v1/promotions/{promotionId}` | `Subscriber` | — | 200 `PromotionDetail` | 401 · 403 · 404 `promotion_not_found` (also when not visible) |
