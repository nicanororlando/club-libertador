# Database Schema: Categories and Seed Data

Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `categories` (catalog module)

| Field | Type | Notes |
|---|---|---|
| `publicId` | string | |
| `code` | string | reference-data key; unique |
| `active` | bool | reference-data flag (always true: deletion removes the document) |
| `name` | string | 2–40 |
| `nameKey` | string | lowercased, accents removed; unique |
| `sortOrder` | int | 0–999 |
| `createdAt`, `updatedAt` | date | |
| `version` | long | incremented by renames, deletes and business create/update (concurrency) |

Indexes: unique `publicId`; unique `nameKey`; `{ sortOrder: 1, publicId: 1 }`; unique `code` (the reference-data key `ReferenceDataSeeder` upserts by: the default's slug, or the public id for admin-created categories). `businesses`: `{ categoryId: 1 }` for the in-use check (created here; spec 13 owns the collection).

## `seedRuns` (shared infrastructure)

`{ contributor (unique), version, ranAt, created, ids: [{ key, value }] }`; `ids` are the ids the contributor published, handed to later contributors when it is skipped. Only written in `Development` and `N2a`.

Migration: new collections; the ten default categories are inserted only when `categories` is empty.
