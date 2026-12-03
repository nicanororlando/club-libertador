# Spec: Admin Members

> Created: 2026-12-01 · Status: Planning · Order: 11 · Model: per task (strong: 2 · standard: 1, 3, 4) · Roadmap: Phase 1 › Admin: members

## Overview

Administrators get the admin area: a dashboard with member stats and a members section to find members, see their subscription, grant or end complimentary access, and grant or revoke the admin role.

## User Stories

### Find a member

As an administrator, I want to search members by name or email and filter by status, so that I can answer a resident's question quickly.

### Give access for free

As an administrator, I want to give a member complimentary access for some months with a plan, without touching Mercado Pago, so that I can onboard partners or fix problems.

### Share the work

As an administrator, I want to make another member an admin, or revoke it, so that the club can have more than one operator.

## Scope

1. **Admin area shell** - `/admin` layout, navigation, dashboard with member stats.
2. **Members list and detail** - search, filter, paging, detail drawer.
3. **Complimentary access** - grant (1–24 months, plan) and end.
4. **Admin role** - grant and revoke, synced to Auth0 for MFA.
5. **Audit** - every admin action logged.

## Out of Scope

- Changing paid Mercado Pago subscriptions (DEC-001), catalog and redemption admin (specs 16, 19).

## Expected Deliverable

1. An admin signed in with MFA opens `/admin`, sees total members and active subscribers, finds a member by email and grants 3 months of BUSINESS; that member's `GET /users/me` shows `entitled: true`, plan BUSINESS.
2. Granting admin to another member makes their next sign-in ask for MFA; revoking your own admin role → 409.
3. A non-admin, or an admin without MFA, gets 403 on every `/api/v1/admin/**` route and is redirected away from `/admin`.
