# Database Schema: Account and Legal

Owned by the members module. Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `members` (changed)

- New field `deletionRequestedAt` (date?, default absent). Index: partial `{ deletionRequestedAt: 1 }` where it is a date (`deletionRequestedAt_set`; documents store `null` when unset, so `$exists` would index every member). Expand-only: no migration.

## `memberDeletions`

| Field | Type | Notes |
|---|---|---|
| `memberId` | string | unique |
| `authSubject` | string | needed for the Auth0 step after the member is gone |
| `requestedAt` | date | |
| `steps` | `[{ name, doneAt }]` | one per personal-data source, `auth0`, `member` |
| `completedAt` | date? | |

Indexes: unique `memberId`; `{ completedAt: 1, requestedAt: 1 }` (stuck deletions, spec 22); TTL on `completedAt` 400 days (proof of deletion).

## `deletedSubjects`

Written in step 3 (schema in spec 07).
