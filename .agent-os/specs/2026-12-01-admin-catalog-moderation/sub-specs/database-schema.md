# Database Schema: Admin Catalog Moderation

Owned by the catalog module. Conventions: `club-api.critical-rules.instructions.md` › MongoDB.

## `businesses` (changed)

- New fields `suspendedReason` (string?, ≤ 200), `suspendedAt` (date?), `suspendedByMemberId` (string?). Index `{ status: 1, createdAt: -1, publicId: 1 }` (admin list) and `{ nameKey: 1 }` (exists, spec 13).

## `promotions` (changed)

- New field `lastEditedByAdmin` (bool, default absent = false). Index `{ status: 1, createdAt: -1, publicId: 1 }` (admin list) and `{ businessId: 1, createdAt: -1 }` (exists, spec 14).

Migration: none (new optional fields, expand-only).
