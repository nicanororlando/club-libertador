# Database Schema: Promotion Publishing

Conventions: `club-api.critical-rules.instructions.md` › MongoDB; timestamps UTC; public ids are UUID strings; indexes are ensured at startup (spec 02).

## `promotions`

| Field | Type | Notes |
|---|---|---|
| `publicId` | string | |
| `businessId`, `ownerMemberId` | string | |
| `title` | string | 3–80 |
| `titleKey` | string | the title as a search key, so a business rename can rebuild `searchText` |
| `description` | string | ≤ 1000 |
| `image` | object? | `{ storageId, url, width, height }` |
| `expiresAt` | date | future, ≤ now + 1 year |
| `status` | enum | `ACTIVE`, `ENDED`, `DELETED` |
| `viewCount` | long | spec 15 |
| `business` | object | denormalized `{ name, categoryId, categoryName, address, phone, hours, suspended, ownerBusinessPlanUntil }` |
| `redemptionLimit` | enum | added by spec 21 |
| `searchText` | string | title + business name, lowercased, accents removed |
| `createdAt`, `updatedAt`, `endedAt?` | date | |
| `version` | long | |

- Indexes: unique `publicId`; **unique `businessId` partial `{ status: "ACTIVE" }`** (DEC-001); feed `{ status: 1, "business.suspended": 1, createdAt: -1, publicId: 1 }` (the `expiresAt > now` and `business.ownerBusinessPlanUntil > now` conditions are residual filters on a small active set; revisit with `explain` in spec 23); `{ "business.categoryId": 1, status: 1, "business.suspended": 1, createdAt: -1, publicId: 1 }` (the feed's sort, so the category filter needs no in-memory sort); `{ status: 1, expiresAt: 1 }` (end job); `{ businessId: 1, createdAt: -1 }` (owner's latest); `{ ownerMemberId: 1 }` (entitlement rewrite, personal data).
- **Visible** promotion at time *t*: `status = ACTIVE && expiresAt > t && business.suspended = false && business.ownerBusinessPlanUntil > t` (single definition, used by specs 15, 18).

## `imageUploads`

`{ storageId (unique), businessId, promotionId, issuedAt, usedAt? }`, TTL on `issuedAt` 15 minutes; single use.
