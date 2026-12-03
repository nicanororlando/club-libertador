# Database Schema: Business Profile

Conventions: `club-api.critical-rules.instructions.md` › MongoDB; timestamps UTC; public ids are UUID strings; indexes are ensured at startup (spec 02).

## `businesses`

| Field | Type | Notes |
|---|---|---|
| `publicId` | string | |
| `ownerMemberId` | string | unique |
| `name`, `nameKey` | string | 2–80 |
| `categoryId` | string | must exist |
| `address` | string | ≤ 160 |
| `phone` | string | ≤ 30, `[0-9 +()-]` |
| `hours` | map | keys `MONDAY`…`SUNDAY`, values ≤ 40 (for example "9 a 13 y 17 a 21") |
| `status` | enum | `ACTIVE`, `SUSPENDED` (admin, spec 16) |
| `ownerBusinessPlanUntil` | date? | from `BusinessEntitlementChanged`; `null` = no business plan |
| `createdAt`, `updatedAt` | date | |
| `version` | long | "touch the parent": every promotion write increments it (spec 14) |

- Indexes: unique `publicId`, unique `ownerMemberId`, `categoryId`, `{ status: 1, ownerBusinessPlanUntil: 1 }`, `nameKey`.

## `members` (changed, members module)

- New field `businessPlanUntil` (date?) storing the last published value, so a change is detected without reading catalog.
