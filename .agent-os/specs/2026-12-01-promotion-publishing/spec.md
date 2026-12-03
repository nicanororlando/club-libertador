# Spec: Promotion Publishing

> Created: 2026-12-01 · Status: Planning · Order: 14 · Model: per task (strong: 2 · standard: 1, 3 · light: 4) · Roadmap: Phase 2 › Promotion publishing

## Overview

A business owner publishes, edits and removes the single active promotion of their business, with an image uploaded directly to Cloudinary and cropped to 16:9.

## User Stories

### Publish my offer

As a business owner, I want to publish a promotion with a title, description, expiry date and photo, so that every member sees my offer.

### Replace or remove it

As a business owner, I want to edit or delete my promotion and publish a new one after it ends, so that I always show my best offer.

## Scope

1. **Promotions** - create, read, edit, delete the business's promotion; at most one active per business, enforced by a unique index (DEC-001).
2. **Images** - signed direct upload to Cloudinary, server-side confirmation, replacement and cleanup; local storage in development.
3. **Lifecycle** - expired promotions end automatically; owner visibility flags denormalized.
4. **Web** - `/comercio/promocion` with form, crop and preview.

## Out of Scope

- Discovery feed (spec 15), redemption limits (spec 21), admin moderation (spec 16).

## Expected Deliverable

1. An owner publishes a promotion with a 16:9 image; `GET /businesses/me/promotion` returns it with the Cloudinary URL; publishing a second while one is active → 409 `promotion_already_active`.
2. After the expiry date passes, the promotion is `ENDED` and the owner can publish a new one.
3. A non-image or oversized upload, or a confirmation with a foreign Cloudinary id, is rejected (400).
