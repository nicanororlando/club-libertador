# Spec: Mercado Pago Subscriptions

> Created: 2026-12-01 · Status: Planning · Order: 09 · Model: per task (strong: 2 · standard: 1, 3, 4) · Roadmap: Phase 1 › Mercado Pago subscriptions; Membership page

## Overview

Members pay their plan monthly with Mercado Pago: checkout with the free trial on their first subscription only, signed webhooks that keep the subscription state in sync, pause, resume, cancel ("botón de baja"), plan change, failed payments, and the membership page that shows and manages it all.

## User Stories

### Subscribe

As a resident, I want to choose a plan and pay with Mercado Pago, starting with the free months the first time, so that I become an active member in a few steps.

### Manage my subscription

As a member, I want to see my status, plan, dates and payments and to pause, resume, change plan or cancel by myself, so that I never need to ask anyone.

### Payments stay in sync

As the club, I want every charge, failure and cancellation in Mercado Pago reflected in the member's access within minutes, so that access always matches payment.

## Scope

1. **Billing module** - Mercado Pago client, subscriptions and payment records, checkout, pause, resume, cancel, plan change, sync.
2. **Webhooks** - signature-verified, idempotent, state re-read from Mercado Pago.
3. **Member state** - members module applies billing events to `subscription` and `trialUsed`.
4. **Jobs** - pause end and daily reconciliation.
5. **Web** - checkout from `/planes`, return page, `/membresia` (status, actions, payments), "Botón de baja" link.

## Out of Scope

- Admin complimentary access (spec 11), refunds and invoices (manual in Mercado Pago), proration on plan change.

## Expected Deliverable

1. On n2a with Mercado Pago test credentials and a test buyer, a member subscribes to CUSTOMER, returns to `/membresia` and sees "Activa" with the trial end date; `GET /users/me` shows `entitled: true`.
2. Pause (2 months), resume, plan change to BUSINESS (charged at once, no new trial) and cancel work from `/membresia` and are reflected in Mercado Pago and in `entitled`.
3. Integration tests cover every webhook transition, invalid signatures, duplicate notifications and Mercado Pago outages (503).
