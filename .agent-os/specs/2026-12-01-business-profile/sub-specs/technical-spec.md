# Technical Spec: Business Profile

## Requirements

### club-api: catalog module, feature `Businesses`

Data: see `database-schema.md`.

- A business is **visible** at time *t* when `status = ACTIVE && ownerBusinessPlanUntil > t`. Promotions carry the same two values denormalized (`business.suspended`, `business.ownerBusinessPlanUntil`, spec 14), so expiry needs no job: visibility is evaluated against "now" in every query.

Routes: see `api-spec.md`.

- Register and edit run in a transaction that increments the category's `version` (concurrency with category delete/rename, spec 12).
- `Catalog.Public.IBusinessDirectory`: `GetVisibleAsync(businessId)`, `GetByOwnerAsync(memberId)` → `{ businessId, name, visible }` (redemption, spec 18).

### Owner entitlement (members → catalog)

- Members computes `businessPlanUntil` for a member: the latest end among the entitlement branches of spec 07 whose plan is BUSINESS or PREMIUM — paid `ACTIVE`/`PAST_DUE` → open-ended (`DateTime.MaxValue`), paid `CANCELLED` → `accessUntil`, complimentary → `complimentary.until`; none → `null`.
- Members publishes `BusinessEntitlementChanged(memberId, businessPlanUntil?)` through the outbox whenever that value changes (after applying billing events, complimentary grants and ends, account deletion). Pure passage of time needs no event because consumers compare the date with "now".
- Catalog handler: sets `ownerBusinessPlanUntil` on the owner's business and on its promotions' `business.ownerBusinessPlanUntil` in one transaction (spec 14 adds the promotions part). The `Business` policy (spec 07) still decides access per request.
- New allowed module dependency: **catalog → members (public events only)**.

### Data

- Seed contributor: 8 businesses across categories owned by seeded BUSINESS/PREMIUM members.
- `IPersonalDataSource` (catalog): export the owner's business; erase deletes it (spec 14 extends to the promotion and image).

### web

- `/comercio` (`session`): no business plan → explanation and link to `/planes`; plan without business → "Registrá tu comercio"; with business → summary card (status, visible or why not), links to Perfil, Promoción (spec 14), Dispositivos (spec 18).
- `/comercio/registro` and `/comercio/perfil` (`business`): one form component (name, category select from `['catalog','categories']`, address, phone, hours per day with "Cerrado" toggle); client validation with the same limits; server errors mapped to fields.
- Navigation adds "Mi comercio" for members with a business plan.

### Automation

- `api/business.spec.ts` (`@regression @backend`): CUSTOMER → 403; BUSINESS (complimentary via the admin account, spec 11) registers, edits, second register → 409. `ui/business-profile.spec.ts` (`@regression @backend`): register and edit, axe.

## Affected Components

- club-api (catalog businesses, members entitlement events), web (`/comercio` pages), automation.

## Existing Pattern Reuse

- Policies and entitlement rule (spec 07), outbox and jobs (spec 02), categories service (spec 12), seed contributors (spec 12), personal-data sources (spec 10).

## Security

- Cites `security.md` › Broken object-level access. Abuse cases → mitigations, each tested: editing another owner's business → impossible (`me` routes only); registering without a business plan → 403; client-sent `status`/`ownerBusinessPlanUntil` ignored (explicit request model); stale visibility after an access end → date compared with "now" in every query (test with `FakeTimeProvider` moving past `accessUntil`).
