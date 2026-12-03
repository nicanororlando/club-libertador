# Database Schema: Plans and Landing

Owned by the members module. Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `plans`

| Field | Type | Notes |
|---|---|---|
| `code` | enum | `CUSTOMER`, `BUSINESS`, `PREMIUM`; unique |
| `displayName` | string | |
| `priceArs` | int | whole pesos |
| `currency` | string | `ARS` |
| `freeMonths` | int | 0–12 |
| `features` | string[] | Spanish copy of DEC-001 |
| `highlighted` | bool | |
| `sortOrder` | int | |
| `active` | bool | false when removed from configuration |
| `updatedAt` | date | |

Indexes: unique `code`; `{ active: 1, sortOrder: 1 }`.

Migration: new collection, filled at startup from configuration (idempotent upsert by `code`).
