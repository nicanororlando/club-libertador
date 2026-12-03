# Technical Spec: Mercado Pago Subscriptions

## Requirements

### Mercado Pago model

- Subscriptions **without an associated plan** (`POST /preapproval`, status `pending`), one per checkout: `reason` "Club Libertador – {displayName}", `external_reference` = checkout id, `payer_email` = member email, `back_url` = `{APP_PUBLIC_URL}/membresia?checkout={checkoutId}`, `auto_recurring` `{ frequency: 1, frequency_type: "months", transaction_amount: plan.priceArs, currency_id: "ARS", start_date }`. The trial is `start_date = now + freeMonths` (calendar months, business time zone) when the member hasn't used it; otherwise `start_date = now`. The member is sent to `init_point`.
- Prices come from `IPlanCatalog` at checkout time; existing subscriptions keep their amount.
- Status mapping (preapproval → our `BillingSubscription.status`): `pending` → `PENDING`, `authorized` → `ACTIVE`, `paused` → `PAUSED`, `cancelled` → `CANCELLED`. Authorized payments: `approved` → `PaymentSucceeded`; `rejected`/failed attempt → `PaymentFailed` (status `PAST_DUE` until a later payment succeeds or Mercado Pago cancels).
- `MercadoPagoClient` (typed, `https://api.mercadopago.com`, `Authorization: Bearer MERCADOPAGO_ACCESS_TOKEN`, `X-Idempotency-Key` = checkout id on create, timeouts 10 s, resilience without retries on unsafe methods); failures → 503 `payments_unavailable`.

### Events (billing → members, through the outbox)

| Event | Members applies |
|---|---|
| `SubscriptionActivated(memberId, plan, trialEndsAt?, paidThrough?)` | `subscription = { status: ACTIVE, plan, trialEndsAt, paidThrough }`; `trialUsed = true` when `trialEndsAt` is set |
| `SubscriptionPaused(memberId, pausedUntil)` | status `PAUSED`, `pausedUntil` |
| `SubscriptionResumed(memberId)` | status `ACTIVE`, clear `pausedUntil` |
| `PaymentSucceeded(memberId, paidThrough)` | status `ACTIVE`, `paidThrough` |
| `PaymentFailed(memberId)` | status `PAST_DUE` |
| `SubscriptionCancelled(memberId, accessUntil)` | status `CANCELLED`, `accessUntil` |

- Handlers are idempotent and ordered by an `occurredAt` + `sequence` per member: an older event never overwrites a newer state (`version` check).
- `accessUntil` on cancel = the later of `trialEndsAt` and `paidThrough` (the member keeps what was paid or the trial already granted), or now when neither is in the future.

### Flows

- **Checkout** (`POST /users/me/subscription/checkout {plan}`): 409 `subscription_active` when an `ACTIVE`/`PAST_DUE` subscription already has that plan; a previous `PENDING` checkout is cancelled at Mercado Pago and replaced. With an `ACTIVE` subscription of another plan this is a **plan change**: no trial; when the new preapproval becomes `authorized`, the old one is cancelled at Mercado Pago with `accessUntil = now` (no event to members for the old one; the new `SubscriptionActivated` wins).
- **Sync** (`POST /users/me/subscription/sync`): reads the member's non-terminal preapprovals from Mercado Pago (`GET /preapproval/search?external_reference=…`) and applies changes; called by `/membresia?checkout=…` on return, so local development works without webhooks.
- **Pause** 1–12 months: only `ACTIVE` (409 `subscription_not_active`); `PUT /preapproval/{id} {status: paused}`; `pausedUntil` = now + months.
- **Resume**: only `PAUSED` (409 `subscription_not_paused`); `PUT {status: authorized}`.
- **Cancel**: `ACTIVE`, `PAST_DUE` or `PAUSED` (409 `no_active_subscription` otherwise); `PUT {status: cancelled}`.
- **Jobs** (hosted, job lock, business time zone): 00:00 resume subscriptions whose `pausedUntil` passed; 03:00 reconciliation of every non-terminal subscription (paged, 100 per batch) and expiry of `PENDING` checkouts older than 24 h.

### Webhooks

- `POST /api/v1/billing/webhooks/mercadopago` (anonymous): verify `x-signature` (`ts`, `v1`) as HMAC-SHA256 of `id:{data.id};request-id:{x-request-id};ts:{ts};` with `MERCADOPAGO_WEBHOOK_SECRET`, constant-time compare, `ts` within 10 minutes; otherwise 401 `invalid_signature`.
- Store the notification in `billingEvents` (unique `notificationKey` = the notification's own id: the body's `id`, or `x-request-id` when absent; never the resource id, because one subscription receives many legitimate notifications) and add a `MercadoPagoNotificationReceived(type, dataId)` outbox entry in the same transaction; answer 200 (also for duplicates and unknown types). The handler re-reads the resource from Mercado Pago (never trusts the body) and applies the transition, so a missed or reordered notification is corrected by the next read or by reconciliation.
- Registered in `AnonymousEndpoints.cs` (spec 02): reason "Mercado Pago notifications, authenticated by `x-signature`".

### web

- `/planes` "Elegir plan" (signed in) → `POST …/checkout` → `window.location.assign(checkoutUrl)`; errors shown inline (`payments_unavailable` → "Mercado Pago no responde, probá en unos minutos").
- `/membresia`: status badge (Activa, Prueba gratis hasta…, Pausada hasta…, Pago pendiente, Cancelada — acceso hasta…, Sin suscripción), plan, dates, complimentary access when present; actions Cambiar plan (→ `/planes`), Pausar (1–12 months select + confirm), Reanudar, Cancelar suscripción (confirm dialog); payments list (paged). On `?checkout=` it calls `sync` and polls `useMe` every 3 s for up to 30 s with "Estamos confirmando tu pago".
- `/membresia/baja`: direct cancellation page linked as "Botón de baja" from the footer on every page (consumer rule, `security.md` §3); anonymous visitors are sent to sign-in and back.
- Unit tests per state and action; mocked e2e for subscribe redirect, pause, cancel.

## Affected Components

- club-api: billing module (new features), members module (event handlers), Mercado Pago typed client.
- web: plans checkout, membership pages.
- automation: specs below.

## Existing Pattern Reuse

- Outbox, job lock, typed client + resilience, `IPlanCatalog`, `IMemberDirectory`, entitlement rule from specs 02, 07, 08.

## Security

- Assets: money, subscription state, payment data (no card data reaches us). Cites `security.md` › Forged Mercado Pago webhooks. Abuse cases → mitigations, each tested: forged or replayed webhook → 401 / dedupe; webhook body claiming `authorized` → ignored, state re-read from Mercado Pago; checkout for another member's preapproval (`external_reference` guessing) → checkout ids are random UUIDs and sync only reads the caller's records; double-submit checkout → `X-Idempotency-Key`; cancel of another member's subscription → impossible (all routes on `users/me`); out-of-order events → version check. Payment amounts come only from `plans`, never from the client.

## Delivery

- Secrets (already in `delivery.md`): `MERCADOPAGO_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET` (test credentials in local/n2a). Variable `APP_PUBLIC_URL`.
- Mercado Pago webhook URL per environment: `https://{host}/api/v1/billing/webhooks/mercadopago` (n2a's path must bypass Cloudflare Access: add an Access bypass policy for exactly that path in the `edge` module).
- Metrics and alerts: `billing_webhooks_total{result}`, `billing_payment_failed_total`, `billing_mp_errors_total`; alert on webhook 401 spikes and Mercado Pago errors (spec 06 rules).
- Automation (n2a): `api/subscription.spec.ts` (`@regression @backend`): checkout returns a `mercadopago.com` URL; pause on a member without subscription → 409; webhook without signature → 401. Full paid checkout is a manual sandbox checklist in `tasks.md` (Mercado Pago's checkout UI isn't automatable reliably).

## Open Questions

- Mercado Pago may require `payer_email` to match the paying account; verify in the sandbox. If it does, ask for the Mercado Pago email at checkout (optional field, default the member email).
