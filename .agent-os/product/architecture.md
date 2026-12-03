# Architecture

> Style: Modular monolith (`club-api`) + SPA (`web`) on one origin
> Repo layout: single repo · Automation owner: this repo
> Decided: 2026-11-30 (DEC-002)

## Why this style

- One developer, a minimal budget and the lean environment mode: one backend to build, deploy, observe and pay for, and one database per environment.
- Several clear business areas (members and plans, billing, catalog, redemption) that change for different reasons: modules with enforced boundaries keep them apart without the cost of separate deployables.
- The previous implementation (three deployables, a gateway and an in-house authorization server) cost about three times the memory and many more variables and ordered deploys for a single-town app; its own rebuild analysis concluded that a modular monolith fits. Auth0 removes the need for an authorization server of our own.
- Expected load (thousands of members, short peaks when shops redeem at the same time) is well within one service; each module owns its data, so any of them can be extracted later.

## Components

| Component | Path | Kind | Stack profile | Owns data | Talks to |
|---|---|---|---|---|---|
| web | `apps/web` | frontend | `web-react` | none (browser state only) | `club-api` (same origin `/api`), Auth0 (Universal Login), Cloudinary (signed direct upload, image delivery) |
| club-api | `services/club-api` | service | `net-services` | MongoDB database `club-libertador` | Auth0 (token validation keys), Mercado Pago (API and webhooks), Cloudinary (upload signatures, deletes) |
| automation | `automation` | automation | `automation-playwright` | none (synthetic test data, cleaned up) | `web` and `club-api` of every environment |
| infra | `infra` | infra | `infra-terraform` | Terraform state (HCP Terraform) | Cloudflare, Azure, MongoDB Atlas |

### Modules of `club-api`

Target design of the specs in `.agent-os/specs/2026-12-01-*` (the spec that builds each part is in brackets).

| Module | Responsibility | Owns (collections) | Public interface | Publishes | Listens to |
|---|---|---|---|---|---|
| `members` | Member linked to the Auth0 subject, admin role, plans, subscription state, complimentary access, entitlements, preferences, account export and deletion | `members`, `deletedSubjects`, `memberDeletions`, `plans` | `IEntitlements`, `IMemberDirectory` [07], `IPlanCatalog` [08], `IMemberAudience` [20] | `MemberCreated`, `AdminRoleChanged` [07], `MemberDeletionRequested`, `MemberDeleted` [10], `BusinessEntitlementChanged` [13] | billing events [09] |
| `billing` | Mercado Pago subscriptions: checkout, pause, resume, cancel, plan change, signed idempotent webhooks, reconciliation, payment history | `billingSubscriptions`, `billingPayments`, `billingEvents` | — | `SubscriptionActivated`, `SubscriptionPaused`, `SubscriptionResumed`, `PaymentSucceeded`, `PaymentFailed`, `SubscriptionCancelled` [09] | — |
| `catalog` | Categories, businesses (one per owner), the single active promotion per business, images, feed and search, view counter, moderation | `categories`, `businesses`, `promotions`, `imageUploads` | `IBusinessDirectory` (visible business, visible promotion, owner's promotion) [13, 14, 19] | `PromotionPublished` [14], `BusinessSuspended`, `BusinessActivated` [16] | `BusinessEntitlementChanged` [13] |
| `redemption` | Live credential, counter-device pairing, verification and automatic recording, limits, analytics, admin report | `credentials`, `pairingCodes`, `counterDevices`, `redemptions`, `redemptionClaims` | — | `RedemptionRecorded` [18] | `BusinessSuspended` [18] |
| `notifications` | Web push subscriptions and new-promotion notifications | `pushSubscriptions`, `notificationLog` [20] | — | — | `PromotionPublished` [20] |
| `shared` | Technical building blocks only: envelope, errors, paging, correlation id, current user, clock, outbox, rate limits, job locks, migrations, seed, personal-data contract | `outbox`, `rateLimits`, `jobLocks`, `migrations`, `seedRuns` (infrastructure) [02, 12] | — | — | — |

Allowed module dependencies (public interfaces and events only): `billing → members`, `catalog → members`, `redemption → members`, `redemption → catalog`, `notifications → members`, `notifications → catalog`, every module → `shared`. No other references; NetArchTest fails the build on a violation (spec 02 writes these edges once).

## Boundaries & communication

- Browser → Cloudflare edge → `/api/*` to `club-api`, everything else to `web`. Same origin: no CORS.
- The browser sends the Auth0 access token as a bearer token; `club-api` validates it and loads the caller's entitlements (plan, subscription status, admin) from `members` on every request, so a subscription change applies on the next request.
- A module calls another only through its `Public` interfaces (in-process, explicit DTOs) and never reads another module's collections.
- Side effects in other modules go through domain events written to an outbox in the same transaction and handled idempotently (for example `SubscriptionActivated` → `members`).
- External inbound calls: Mercado Pago webhooks to `/api/v1/billing/webhooks/mercadopago` (signature verified, then the state is re-read from the Mercado Pago API).
- Counter devices (the shop's phones) authenticate with a second scheme, `CounterDevice`: a revocable `__Host-` cookie created by pairing with a one-time code, not an Auth0 account [18].
- Anonymous endpoints are an explicit, tested list (`AnonymousEndpoints.cs`) [02]: health probes, plans, client errors, the Mercado Pago webhook, device pairing, the VAPID public key.
- Outbound dependencies, each through a typed client with the resilience handler: Auth0 Management API [07], Mercado Pago [09], Cloudinary [14], Web Push services [20].
- Every HTTP API follows `.github/playbooks/architecture/api-conventions.md`.

## Data ownership

- One MongoDB database per environment (`club-libertador`); each collection belongs to exactly one module (table above).
- References across modules are by id only; read models that need data from two modules are built from events, never with cross-module joins.
- Personal data stays in `members` (email, name) and `redemption` (who redeemed where); card data never reaches us (Mercado Pago holds it).

## Capacity assumptions

- **Sized for:** 5,000–10,000 members and 50–150 businesses within a year; about 1,500 daily active users; peaks of 20–50 requests per second (evenings, weekends, several counters redeeming at once); data growth under 1 GB per year plus images in Cloudinary.
- **Watch:** MongoDB Atlas M0 limits (storage 512 MB, operation throughput and connections); Cloudflare Workers free quota (100,000 requests per day) on `/api/*`; Container Apps cold starts if prod scales to zero (prod keeps one replica); Auth0 free tier (25,000 monthly active users); Cloudinary free credits.
- **Verified by:** k6 against n2a (feed, promotion detail, credential refresh, redemption verify) with 200 virtual users for 10 minutes; thresholds p95 < 500 ms and error rate < 1%; run before go-live and before each product phase release.
- **Next step up:** at 10×: Atlas Flex or M10, Workers Paid, two Container Apps replicas, rate-limit buckets and caches tuned; extract `redemption` into its own service only if its load or release cadence diverges.

## Evolution path

- Extract `redemption` (or `billing`) into `services/{name}` when it needs independent scaling, an independent release cadence, or a separate owner; its data and public interface already stand alone.
- Add wallet passes (Google Wallet rotating barcodes, Apple Wallet) as another credential channel of `redemption` if members ask for them (`ideas.md`).
- Move search to Atlas Search when the catalog grows past a few thousand promotions.
