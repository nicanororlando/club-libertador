# Database Schema: Sign-in and Members

Conventions: `club-api.critical-rules.instructions.md` › MongoDB; timestamps UTC; public ids are UUID strings; indexes are ensured at startup (spec 02).

## `members`

| Field | Type | Notes |
|---|---|---|
| `_id` | ObjectId | internal |
| `publicId` | string (UUID) | the member id everywhere |
| `authSubject` | string | Auth0 `sub`; unique |
| `email`, `emailLower` | string | from the token claim, refreshed when it changes |
| `emailVerified` | bool | from the token claim |
| `displayName` | string | `name` claim, ≤ 60 |
| `isAdmin` | bool | default false |
| `subscription` | object? | `{ status: ACTIVE\|PAST_DUE\|PAUSED\|CANCELLED, plan, trialEndsAt?, pausedUntil?, paidThrough?, accessUntil? }`, written by spec 09 |
| `trialUsed` | bool | spec 09 |
| `complimentary` | object? | `{ plan, until, grantedBy }`, spec 11 |
| `createdAt`, `updatedAt` | date (UTC) | |
| `version` | long | optimistic concurrency |

- Indexes: unique `publicId`; unique `authSubject`; `emailLower`; `isAdmin` (partial `isAdmin: true`).

## `deletedSubjects`

Tombstones written by account deletion (spec 10) so a still-valid access token can't recreate a deleted member: `{ authSubject (unique), deletedAt }`, TTL on `deletedAt` 31 days (longer than the refresh-token lifetime). Created empty here; the resolution middleware reads it only when no member exists.
