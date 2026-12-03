# Spec: Capacity and Go-live

> Created: 2026-12-01 · Status: Planning · Order: 23 · Model: per task (strong: 2, 3 · standard: 1, 4 · light: 5) · Roadmap: Phase 4 › Capacity hardening

## Overview

Prove the system holds thousands of members, then take production live: apply the prod stack, configure the prod identity tenant, payments, email and backups, and run the go-live checklist of `delivery.md`.

## User Stories

### Ready for the town

As the owner, I want evidence that the app stays fast at the expected peak, so that the launch doesn't fail under load.

### Launch safely

As the owner, I want a checklist-driven go-live with a tested rollback and restore, so that real members' data and money are safe from day one.

## Scope

1. **Capacity** - full k6 suite on n2a with seeded volume, tuning, results recorded.
2. **Prod data tier** - Atlas Flex with snapshots in prod; restore test.
3. **Prod identity and email** - prod Auth0 tenant applied with a custom email provider.
4. **Go-live** - the `delivery.md` checklist end to end, `PROD_BACKEND_ENABLED=true`.
5. **Risk review** - DEC-007 (open Atlas access list) revisited; security review of the whole system.

## Out of Scope

- Marketing and business onboarding.

## Expected Deliverable

1. A k6 report on n2a with 10,000 seeded members, 150 businesses and 200 VUs meets every threshold in `delivery.md`.
2. `https://clublibertador.com` serves the full app; a real low-value subscription is charged, redeemed at a paired device and refunded; `@readonly` automation passes hourly.
3. A rollback through `promote.yml` and an Atlas snapshot restore into a scratch cluster were performed and recorded.
