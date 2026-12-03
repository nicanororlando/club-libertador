# Database Schema: Preferences and Push Notifications

Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `members.preferences` (members, changed)

`{ theme: SYSTEM|LIGHT|DARK, textSize: NORMAL|LARGE, favoriteCategoryIds: string[] (≤ 10), notifyNewPromotions: bool }`, absent = defaults. Index `{ "preferences.favoriteCategoryIds": 1, "preferences.notifyNewPromotions": 1, publicId: 1 }` (audience paging). Expand-only, no migration.

## `pushSubscriptions` (notifications, new)

| Field | Type | Notes |
|---|---|---|
| `publicId` | string | |
| `memberId` | string | |
| `endpoint` | string | https, allowlisted push host, ≤ 1000; unique |
| `p256dh`, `auth` | string | subscription keys |
| `userAgent` | string | ≤ 200 |
| `createdAt`, `lastSuccessAt?` | date | |
| `failures` | int | deleted after 5 |

Indexes: unique `endpoint`; `memberId`; `{ lastSuccessAt: 1 }` (idle cleanup, spec 22).

As implemented: `activeAt` (last subscribe or successful send) drives the idle cleanup instead of `lastSuccessAt` (a subscription that never received a push would otherwise never expire); indexes `endpoint_unique`, `memberId_activeAt` (list and trim to 10 per member), `activeAt`.

## `notificationLog` (notifications, new)

`{ memberId, day (business date string), promotionId, sentAt }`. Indexes: unique `{ memberId: 1, day: 1 }`; TTL on `sentAt` 30 days.
