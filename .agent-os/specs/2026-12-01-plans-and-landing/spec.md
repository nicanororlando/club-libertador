# Spec: Plans and Landing

> Created: 2026-12-01 · Status: Planning · Order: 08 · Model: per task (standard: 1, 2 · light: 3) · Roadmap: Phase 1 › Landing and plans

## Overview

Visitors understand the club and its three plans before signing in: a public landing page and a plans page fed by the plans reference data in the members module.

## User Stories

### Understand the club

As a visitor, I want a landing page that explains how the club works and what businesses take part, so that I decide to join.

### Compare plans

As a visitor, I want to see the three plans with their monthly price, free months and features, so that I pick the right one and start subscribing.

## Scope

1. **Plans reference data** - plans from configuration upserted at startup, `GET /api/v1/plans`.
2. **Landing page** - `/` for visitors: hero, how it works, categories preview, plans teaser, call to action.
3. **Plans page** - `/planes` with plan cards and "Elegir plan" leading to sign-in and then to checkout (spec 09).
4. **SEO and sharing** - title, description, Open Graph tags, `robots.txt` (prod indexable, n2a not).
5. **Pre-launch mode** - before go-live, prod serves only the landing page with "Muy pronto" (no sign-in, no API calls).

## Out of Scope

- Checkout and payment (spec 09); real promotions on the landing page (spec 15 shows them only to members).

## Expected Deliverable

1. Anonymous `GET /api/v1/plans` returns the three plans of DEC-001 sorted, with `Cache-Control: public, max-age=300`.
2. On mobile and desktop, `/` and `/planes` render in Spanish with axe passing; "Elegir plan" on a plan signs the visitor in and returns them to `/planes?plan={code}`.
3. Changing a price in the n2a configuration and restarting the Container App changes the price shown, without a rebuild.
