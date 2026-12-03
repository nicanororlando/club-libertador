# Spec: Counter Devices and Redemption

> Created: 2026-12-01 · Status: Planning · Order: 18 · Model: per task (strong: 1, 2 · standard: 3, 4) · Roadmap: Phase 3 › Counter devices; Scan and verify; Two-word fallback

## Overview

Business owners pair the shop's phones once; employees scan a member's QR with the phone's normal camera or type the two words, and see a big green screen (member name, promotion) or a red one; every valid redemption is recorded automatically.

## User Stories

### Pair the shop's phone

As a business owner, I want to pair the counter phones with a one-time code and revoke them later, so that only my staff can record redemptions.

### Scan and go

As a shop employee, I want to point the camera at the member's QR and see green or red at once, so that the line keeps moving.

### Type the words

As a shop employee, when the camera fails I want to type the two words from the member's screen, so that the redemption still works.

## Scope

1. **Counter devices** - pairing codes, device pairing with a host-only cookie, list and revoke, revocation on suspension.
2. **Redemption** - verify token or words, check membership and the business's visible promotion, record the redemption, single use.
3. **Unpaired phones** - a red "not paired" screen with no member data (DEC-001).
4. **Web** - `/comercio/dispositivos` (owner), `/mostrador/vincular`, `/mostrador` (words form), `/r/:token` (result screens).

## Out of Scope

- Analytics and reports (spec 19), redemption limits (spec 21).

## Expected Deliverable

1. On n2a, the owner pairs an Android and an iPhone (in the browsers their cameras open); scanning an active member's QR shows green with the member's name and the promotion, and the redemption is recorded.
2. Scanning the same QR again → red "Esta credencial ya se usó"; an expired one → red "Credencial vencida, pedile que la actualice"; an inactive member → red "La membresía no está activa"; a phone that isn't paired → red "Este celular no está vinculado a un comercio" with no member data.
3. Typing the two words on `/mostrador` records the redemption; five wrong attempts lock the device for 10 minutes (429).
4. After merge, real devices (iOS Safari and Camera, Android Chrome, Samsung Internet) pair, scan and use words on n2a (outcome recorded in `web.overview.instructions.md` › Common issues), and `perf/redemption.js` meets p95 < 300 ms.
