# Database Schema: Counter Devices and Redemption

Conventions: `club-api.critical-rules.instructions.md` › MongoDB; timestamps UTC; public ids are UUID strings; indexes are ensured at startup (spec 02).

| Collection | Fields | Indexes |
|---|---|---|
| `pairingCodes` | `codeHash` (SHA-256), `businessId`, `createdByMemberId`, `expiresAt` (10 min), `usedAt?` | unique `codeHash`; TTL `expiresAt` + 1 h |
| `counterDevices` | `publicId`, `businessId`, `name` (2–40), `tokenHash` (SHA-256 of a 32-byte random token), `pairedAt`, `lastSeenAt`, `revokedAt?`, `revokedReason?`, `version` (failed word attempts live in the shared `rateLimits`, spec 02) | unique `publicId`; unique `tokenHash`; `{ businessId: 1, revokedAt: 1 }` |
| `redemptions` | `publicId`, `businessId`, `businessName`, `promotionId`, `promotionTitle`, `memberId`, `memberDisplayName`, `deviceId`, `method` (`QR`, `WORDS`), `credentialId`, `redeemedAt` | unique `publicId`; unique `credentialId`; `{ redeemedAt: -1, publicId: 1 }`; `{ businessId: 1, redeemedAt: -1 }`; `{ promotionId: 1, redeemedAt: -1 }`; `{ memberId: 1, redeemedAt: -1 }` |

## As implemented (2026-12-02)

- `counterDevices` also stores `ownerMemberId` (so erasing the owner revokes the devices even after catalog deleted the business), indexed with `pairedAt` (`ownerMemberId_pairedAt`); the business index is `{ businessId: 1, revokedAt: 1, pairedAt: -1 }` (list sort); TTL `revokedAt` 90 days (`security.md` retention). `pairingCodes` also stores `createdAt`.
- `redemptions` business index is `{ businessId: 1, redeemedAt: -1, publicId: 1 }` so the admin report's sort ends on a unique field.
- Word-attempt counters live in the shared `rateLimits` (policies `word-failures-device` and `word-failures-business`, fixed 10-minute windows).
