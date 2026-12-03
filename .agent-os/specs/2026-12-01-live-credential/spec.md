# Spec: Live Credential

> Created: 2026-12-01 · Status: Planning · Order: 17 · Model: per task (strong: 2 · standard: 1, 3 · light: 4) · Roadmap: Phase 3 › Live credential

## Overview

An active member opens their live credential: a QR with a signed, single-use token that renews every 25 seconds, two rotating words as a fallback, their name, a live clock and an animation, so that a screenshot or a recording is useless.

## User Stories

### Show my credential

As a member at the counter, I want one tap to show a big QR and two words, so that the employee confirms my membership in seconds.

### Can't be copied

As the club, I want every credential to expire within a minute and work only once, so that screenshots and shared accounts don't work.

## Scope

1. **Credential issuing** - `POST /api/v1/users/me/credential` for entitled members: signed token, QR URL, two words, expiry.
2. **Credential store** - short-lived credential records with single use and word uniqueness.
3. **Word lists** - curated Spanish nouns and agreeing adjectives (≥ 500,000 pairs).
4. **Web** - `/credencial` full screen with QR, words, name, live clock, animation, auto-refresh, wake lock; shortcut on the member home.

## Out of Scope

- Verifying and recording redemptions (spec 18), wallet passes (IDEA-001), offline credentials.

## Expected Deliverable

1. On a phone, an entitled member opens `/credencial`; the QR and words change every 25 s, the clock ticks, and the screen stays on.
2. A non-entitled member sees "Tu membresía no está activa" with a link to `/membresia`; the API answers 403 `subscription_required`.
3. Unit tests prove token signature, expiry (45 s), key rotation and word uniqueness among unexpired credentials; after merge, `perf/credential.js` on n2a meets p95 < 300 ms (result recorded in `delivery.md`).
