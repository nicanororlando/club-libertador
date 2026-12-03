# Database Schema: Live Credential

Owned by the redemption module. Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `credentials`

| Field | Type | Notes |
|---|---|---|
| `publicId` | string | the token's `jti`: 128-bit random, base64url |
| `memberId` | string | |
| `wordsKey` | string | `"{noun} {adjective}"` lowercased, accents removed |
| `window` | long | `floor(issuedAt / 30 s)` |
| `issuedAt` | date | |
| `expiresAt` | date | `issuedAt + 45 s` |
| `usedAt`, `usedByDeviceId` | date?, string? | set atomically once (spec 18) |

Indexes: unique `publicId`; unique `{ wordsKey: 1, window: 1 }`; `{ wordsKey: 1, expiresAt: 1 }` (words lookup and uniqueness check); `{ memberId: 1 }` (erase); TTL on `expiresAt` with `expireAfterSeconds: 600`.

Migration: new collection.
