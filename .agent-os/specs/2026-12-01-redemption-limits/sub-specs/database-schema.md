# Database Schema: Redemption Limits

Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `promotions` (catalog, changed)

- New field `redemptionLimit` (enum string). Migration `catalog-00N-redemption-limit`: set `NONE` where missing, in batches; reads treat a missing value as `NONE` until it runs (expand-only).

## `redemptionClaims` (redemption, new)

| Field | Type | Notes |
|---|---|---|
| `_id` | string | base64url SHA-256 of the claim key (technical spec) |
| `promotionId` | string | for diagnostics only |
| `expiresAt` | date | TTL |

Indexes: `_id` (unique by definition); TTL on `expiresAt` (`expireAfterSeconds: 0`).

## As implemented (2026-12-02)

- Migration id `catalog-001-redemption-limit` (the catalog's first).
