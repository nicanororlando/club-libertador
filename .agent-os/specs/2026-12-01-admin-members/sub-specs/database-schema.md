# Database Schema: Admin Members

Owned by the members module. Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `members` (changed)

- New field `nameKey` (string: `displayName` lowercased, accents removed), maintained with every name change by the resolution middleware (spec 07).
- `complimentary` (spec 07 shape) is written here.
- New indexes: `{ nameKey: 1 }`, `{ createdAt: -1, publicId: 1 }`, `{ "subscription.status": 1, createdAt: -1 }`, `{ "complimentary.until": 1 }`. (`emailLower` exists from spec 07.)

Migration `members-002-name-key`: backfill `nameKey` for existing members in batches (expand-only; reads tolerate a missing `nameKey`).
