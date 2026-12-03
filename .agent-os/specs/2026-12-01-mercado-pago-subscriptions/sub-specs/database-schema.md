# Database Schema: Mercado Pago Subscriptions

Owned by the billing module. Timestamps UTC `DateTime`; ids are public UUID strings.

## `billingSubscriptions`

| Field | Type | Notes |
|---|---|---|
| `publicId` | string | checkout id, also Mercado Pago `external_reference` |
| `memberId` | string | members `publicId` |
| `plan` | enum | |
| `amountArs` | int | price at checkout |
| `mpPreapprovalId` | string? | set when Mercado Pago returns it |
| `status` | enum | `PENDING`, `ACTIVE`, `PAST_DUE`, `PAUSED`, `CANCELLED`, `EXPIRED` |
| `trialEndsAt`, `pausedUntil`, `paidThrough`, `nextPaymentDate` | date? | |
| `replacesSubscriptionId` | string? | plan change |
| `createdAt`, `updatedAt` | date | |
| `version` | long | optimistic concurrency |

Indexes: unique `publicId`; unique `mpPreapprovalId` (partial, exists); `{ memberId: 1, status: 1 }`; `{ status: 1, pausedUntil: 1 }`; `{ status: 1, createdAt: 1 }` (pending expiry).

## `billingPayments`

`publicId`, `memberId`, `subscriptionId`, `mpPaymentId` (unique), `amountArs`, `status`, `paidAt`. Indexes: unique `mpPaymentId`; `{ memberId: 1, paidAt: -1, publicId: 1 }`.

## `billingEvents`

`notificationKey` (unique: Mercado Pago's notification id, or `x-request-id`), `type`, `action`, `dataId`, `receivedAt`, `processedAt?`, `result?`. Indexes: unique `notificationKey`; `dataId`; TTL on `receivedAt` (180 days).

## Migration

New collections only; indexes created by the module's `IIndexDefinitions` at startup (spec 02). No change to existing data.

## As implemented (2026-12-02)

- `billingSubscriptions` also stores `checkoutUrl` (the `init_point`), `accessUntil` and `nextPaymentDate`; the partial unique index on `mpPreapprovalId` filters on `$type: "string"` (missing ids are stored as `null`). The status indexes end on `publicId` (`{ status, pausedUntil, publicId }`, `{ status, createdAt, publicId }`) so the jobs page with a stable cursor, and `{ memberId: 1, createdAt: -1, publicId: 1 }` serves the member's current subscription and the export.
- `billingPayments` also stores `plan`, `createdAt` and `updatedAt`; `mpPaymentId` is Mercado Pago's authorized payment id. On account deletion `memberId` becomes `deleted` in both collections (kept for accounting).
- `members` gains `subscriptionEventAt` and `subscriptionEventSequence` (the last applied billing event, for ordering).
- Local only (`MercadoPago:Mode = Fake`): `devMercadoPagoPreapprovals` (unique `externalReference`) and `devMercadoPagoPayments` (`preapprovalId`).