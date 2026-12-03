# API Spec: Counter Devices and Redemption

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Body | Success | Errors |
|---|---|---|---|---|
| `POST /api/v1/businesses/me/devices/pairing-codes` | `Business`, rate 10/hour | — | 201 `{ code, expiresAt }` | 404 `business_not_found` · 409 `business_suspended` |
| `GET /api/v1/businesses/me/devices` | `Business` | — | 200 `DeviceResponse[]` (not revoked, ≤ 20) | 404 |
| `DELETE /api/v1/businesses/me/devices/{deviceId}` | `Business` | — | 204 | 404 `device_not_found` |
| `POST /api/v1/devices` | anonymous, rate `sensitive` (5/min per IP) | `{ code, name }` | 201 `{ deviceId, businessName }` + `Set-Cookie` | 400 · 404 `invalid_pairing_code` (unknown, expired or used) · 409 `business_suspended` / `device_limit_reached` (20) |
| `GET /api/v1/devices/me` | `CounterDevice` | — | 200 `{ deviceName, businessName, promotion: { title, expiresAt } \| null }` | 401 · 403 |
| `DELETE /api/v1/devices/me` | `CounterDevice` | — | 204, cookie cleared | 401 |
| `POST /api/v1/redemptions` | `CounterDevice`, rate 30/min per device | `{ token }` or `{ words: [noun, adjective] }` | 201 `RedemptionResult` | see below |

`DeviceResponse`: `{ id, name, pairedAt, lastSeenAt }`. `RedemptionResult`: `{ id, memberDisplayName, promotionTitle, redeemedAt, method }`.

Redemption errors (the web maps each to a red screen; no member data in any error):

| Status / code | When |
|---|---|
| 400 `invalid_field` | neither or both of `token` and `words` |
| 401 `device_not_paired` | no or invalid device cookie |
| 403 `business_not_visible` | the device's business is suspended or its owner lost the plan |
| 422 `credential_invalid` | bad signature, unknown token, or words matching no unexpired credential |
| 422 `credential_expired` | token past `exp` or credential expired |
| 422 `credential_used` | credential already used |
| 422 `membership_inactive` | the member isn't entitled now (`IEntitlements`) |
| 422 `no_active_promotion` | the business has no visible promotion |
| 409 `ambiguous_code` | the words match two unexpired credentials (rescan the QR) |
| 429 `rate_limited` / `device_locked` | 30/min per device; 5 failed word attempts within 10 min on the device, or 20 across the business → words locked 10 min |
