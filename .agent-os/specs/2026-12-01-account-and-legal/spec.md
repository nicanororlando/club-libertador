# Spec: Account and Legal

> Created: 2026-12-01 · Status: Planning · Order: 10 · Model: per task (strong: 1 · standard: 2, 3) · Roadmap: Phase 1 › Account and legal

## Overview

Members can read the terms and privacy policy, download their data and delete their account by themselves, as Ley 25.326 requires; deletion cancels the subscription and erases or anonymizes their data in every module.

## User Stories

### Know the rules

As a visitor, I want to read the terms and the privacy policy before joining, so that I know how my data is used.

### Take my data

As a member, I want to download everything the club holds about me, so that I can exercise my right of access.

### Leave for good

As a member, I want to delete my account from the app, so that my subscription stops and my data is erased.

## Scope

1. **Legal pages** - `/terminos` and `/privacidad`, linked from the footer and from sign-up.
2. **Account page** - `/cuenta`: name, email, sign-in method note, export, delete.
3. **Export** - `GET /api/v1/users/me/export` aggregating every module's personal data.
4. **Deletion** - `DELETE /api/v1/users/me` with an asynchronous erasure across modules, Mercado Pago and Auth0.

## Out of Scope

- Scheduled retention (spec 22); legal text authorship (the owner provides or approves it).

## Expected Deliverable

1. `/terminos` and `/privacidad` render on mobile and desktop and are linked from the footer.
2. A member downloads a JSON file with their member, subscription, payments and (when present) business, promotion and redemptions.
3. After deleting the account on n2a: the Mercado Pago subscription is cancelled, the member can't sign in, `GET /admin/members` no longer lists them, and their redemptions remain only as anonymized counts.
