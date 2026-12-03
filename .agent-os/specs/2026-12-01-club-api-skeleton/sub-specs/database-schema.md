# Database Schema: Club API Skeleton

Shared infrastructure collections (owned by `Infrastructure/`, never read by module code directly). Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

| Collection | Fields | Indexes |
|---|---|---|
| `outbox` | `publicId`, `type`, `payload` (BSON), `occurredAt`, `handlers: [{ name, completedAt?, attempts, lastError? }]`, `completedAt?` | unique `publicId`; `{ completedAt: 1, occurredAt: 1 }` (pending scan); TTL on `completedAt` (7 days) |
| `rateLimits` | `key` (`{policy}:{partition}:{window}`), `count`, `expiresAt` | unique `key`; TTL on `expiresAt` |
| `jobLocks` | `name`, `owner`, `lockedUntil` | unique `name` |
| `migrations` | `id` (`{module}-{nnn}-{name}`), `appliedAt` | unique `id` |

Migration: none (new collections). The local MongoDB runs as a single-node replica set because the outbox writes inside transactions.
