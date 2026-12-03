# API Spec: Redemption Limits

Conventions: `.github/playbooks/architecture/api-conventions.md`. Changes to routes of specs 14, 15, 16 and 18 (additive):

| Route | Change |
|---|---|
| `POST`/`PUT /api/v1/businesses/me/promotion` (spec 14), `POST /api/v1/admin/promotions`, `PUT /api/v1/admin/promotions/{promotionId}` (spec 16) | request field `redemptionLimit` (optional, default `NONE`); invalid value → 400 `invalid_field` |
| `GET /api/v1/businesses/me/promotion`, `GET /api/v1/promotions/{promotionId}`, admin promotion responses | response field `redemptionLimit` |
| `POST /api/v1/redemptions` (spec 18) | new error 422 `redemption_limit_reached` with `detail: { limit: "ONCE_PER_DAY" \| "ONCE_PER_PROMOTION" }` |
