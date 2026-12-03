# Technical Spec: Redemption Limits

## Requirements

### club-api

- Catalog (spec 14 model): `promotions.redemptionLimit` ∈ {`NONE`, `ONCE_PER_DAY`, `ONCE_PER_PROMOTION`}, default `NONE`; added to `PromotionRequest` (owner, spec 14) and the admin requests (spec 16), to `OwnPromotionResponse`, `PromotionDetail` (spec 15) and to `IBusinessDirectory.GetVisiblePromotionAsync` (spec 14). Data and migration: `database-schema.md`.
- Redemption (spec 18 flow, step 5): when the limit isn't `NONE`, the same transaction inserts a **claim** into `redemptionClaims` before the redemption:
  - `_id` = base64url SHA-256 of `"{promotionId}:{memberId}"` (`ONCE_PER_PROMOTION`) or `"{promotionId}:{memberId}:{businessDate}"` (`ONCE_PER_DAY`, date in Buenos Aires). The member id is a random UUID, so the claim can't be linked to a person once the member is gone; redemptions themselves never store a limit key.
  - `expiresAt`: end of the business day + 1 day (`ONCE_PER_DAY`) or the promotion's `expiresAt` + 1 day (`ONCE_PER_PROMOTION`); a TTL index removes claims, so retention (spec 22) and account deletion (spec 10) need nothing more.
  - A duplicate `_id` aborts the transaction → 422 `redemption_limit_reached` with `detail.limit`; the credential stays used because step 2 of spec 18 consumed it outside the transaction.
- Changing the limit of an existing promotion applies to future redemptions only.
- OpenAPI: additive fields only (`oasdiff` passes). New error code in `api-spec.md`.

### web

- Promotion form (owner and admin): "Límite por socio" select (Sin límite, Una vez por día, Una sola vez).
- Promotion detail (spec 15): badge "1 canje por día" / "1 canje por socio" when set.
- Counter red screen: `redemption_limit_reached` → "Ya usó esta promoción hoy" (`ONCE_PER_DAY`) or "Ya usó esta promoción" (`ONCE_PER_PROMOTION`), from `detail.limit`.

### Automation

- `api/redemption-limits.spec.ts` (`@regression @backend`): limit once per day → second redemption 422; `NONE` → both 201.

## Affected Components

- club-api (catalog promotions, redemption flow), web (forms, detail, red screen), automation.

## Existing Pattern Reuse

- Redemption flow and error mapping (spec 18), promotion requests and responses (specs 14–16), `BusinessTime` (spec 02).

## Security

- Race: concurrent redemptions of the same member under a limit, from two devices → exactly one 201 (unique `_id`; integration test with parallel requests).
- Privacy: no member identity in claims beyond a one-way hash of a random id; claims expire.
