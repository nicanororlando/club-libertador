# API Spec: Mercado Pago Subscriptions

Conventions: `.github/playbooks/architecture/api-conventions.md`. All routes except the webhook use policy `Member` (spec 07) and only act on the caller's own records. Every authenticated route can also return 401, 403 (`email_not_verified`) and 429.

| Method & path | Purpose | Body / query | Success | Errors |
|---|---|---|---|---|
| `POST /api/v1/users/me/subscription/checkout` | Start a subscription or plan change | `{ plan: CUSTOMER\|BUSINESS\|PREMIUM }` | 201 `{ checkoutId, checkoutUrl }` | 400 `invalid_field` · 409 `subscription_active` · 503 `payments_unavailable` |
| `POST /api/v1/users/me/subscription/sync` | Re-read state from Mercado Pago | — | 200 `MeResponse.subscription` | 503 `payments_unavailable` |
| `POST /api/v1/users/me/subscription/pause` | Pause 1–12 months | `{ months: 1..12 }` | 200 subscription | 400 · 409 `subscription_not_active` · 503 |
| `POST /api/v1/users/me/subscription/resume` | Resume a paused subscription | — | 200 subscription | 409 `subscription_not_paused` · 503 |
| `DELETE /api/v1/users/me/subscription` | Cancel ("botón de baja") | — | 200 subscription (with `accessUntil`) | 409 `no_active_subscription` · 503 |
| `GET /api/v1/users/me/payments` | Payment history | `offset`, `limit` (≤ 50), sort `-paidAt` | 200 paged `PaymentResponse` | 400 |
| `POST /api/v1/billing/webhooks/mercadopago` | Mercado Pago notifications | Mercado Pago body; headers `x-signature`, `x-request-id` | 200 | 401 `invalid_signature` · 400 malformed |

`PaymentResponse`: `{ id, amountArs, status: APPROVED|REJECTED|REFUNDED, plan, paidAt }`.

Rate limits: checkout, pause, resume and cancel 5/min per member; webhook 600/min per IP (Mercado Pago's ranges aren't allowlisted).
