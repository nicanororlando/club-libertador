# Spec: Promotion Discovery

> Created: 2026-12-01 · Status: Planning · Order: 15 · Model: per task (standard: 1, 2 · light: 3) · Roadmap: Phase 2 › Promotion feed; Promotion detail

## Overview

Members find promotions fast: the member home shows image-first promotion cards with category filters and server-side search, and each promotion has a detail page with the business's address, phone and hours.

## User Stories

### Browse and filter

As a member, I want to scroll large promotion cards and filter by category, so that I find a deal in a few seconds.

### Search

As a member, I want to search by promotion or business name, accents or not, so that I find a specific shop.

### See the details

As a member, I want a promotion page with the full description, address, phone, hours and expiry, so that I know where to go and until when.

## Scope

1. **Feed API** - visible promotions with paging, category filter and search.
2. **Detail API** - one visible promotion, counting a view.
3. **Member home** - `/` for signed-in members: credential shortcut (spec 17 fills it), search, category chips, cards, "Cargar más".
4. **Detail page** - `/promociones/:promotionId`, shareable.
5. **Performance** - k6 script and web vitals budget.

## Out of Scope

- Favorite categories first (spec 20), redemption (specs 17–18).

## Expected Deliverable

1. On n2a with seed data, an entitled member sees the seeded promotions newest first, filters by "Restaurantes", finds "panaderia" (without accent), opens a promotion and its view count increases.
2. A non-entitled member is sent to `/planes`; a promotion of a suspended or expired business → 404.
3. k6 on n2a: feed and detail p95 < 500 ms at 200 VUs; the home page LCP < 2.5 s on a mid-range mobile profile.
