# Technical Spec: Admin Catalog Moderation

## Requirements

### club-api: catalog module, feature `Admin`

All routes: policy `Admin`; can also return 401, 403 and 429. Services reuse the owner services of specs 13–14 with an "acting admin" context (no owner filter) so every rule (one active promotion, image checks, "touch the parent") is shared.

Routes: see `api-spec.md`.

- `AdminBusinessResponse` = `BusinessResponse` (spec 13) + `{ ownerMemberId, ownerBusinessPlanUntil, suspendedReason }`; `AdminPromotionResponse` = `OwnPromotionResponse` (spec 14) + `{ businessId, businessName, lastEditedByAdmin }`.
- Suspend/activate: one transaction sets `status` (+ `suspendedReason`), increments `version`, rewrites `business.suspended` on its promotions, and adds `BusinessSuspended(businessId)` / `BusinessActivated(businessId)` to the outbox (redemption revokes devices in spec 18). Admin edits of an admin-suspended business are allowed (owners get 409). New fields: `database-schema.md`.
- Audit log entries for every write (`Audit` category, ids only).
- Admin promotion edits leave the owner as owner; the promotion records `lastEditedByAdmin: true` (shown to the owner as "Editada por la administración").

### web

- `/admin/comercios`: `DataTable` with status filter and search, row → drawer with profile form, owner's business plan end date, suspend (reason required) / activate.
- `/admin/promociones`: `DataTable` with status filter and business filter, create dialog (business picker searching `/admin/businesses?q=`), edit dialog, delete confirm, image upload reusing the crop component of spec 14.
- Dashboard card "Catálogo". Navigation adds "Comercios", "Promociones".

### Automation

- `api/admin-catalog.spec.ts` (`@regression @backend`): suspend a `dataFactory` business → its promotion `GET` → 404 for a member; activate → 200; create on behalf; non-admin → 403. `ui/admin-catalog.spec.ts` (`@regression @backend`) with axe.

## Affected Components

- club-api (catalog admin), web (admin pages), automation.

## Existing Pattern Reuse

- Owner services, image flow, `DataTable`, dashboard cards, outbox: specs 11–14. No duplicated rules: admin endpoints call the same services.

## Security

- Cites `security.md` › Broken object-level access (function-level checks). Abuse cases → mitigations, each tested: non-admin on admin routes → 403; owner reactivating their own suspended business → impossible (no owner route); admin action without trace → audit entry asserted.
