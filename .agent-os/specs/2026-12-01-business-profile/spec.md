# Spec: Business Profile

> Created: 2026-12-01 · Status: Planning · Order: 13 · Model: per task (strong: 1 · standard: 2, 3) · Roadmap: Phase 2 › Business profile

## Overview

A member with the Business or Premium plan registers their business (one per owner) and keeps its profile up to date; the business stays visible only while the owner's membership is active.

## User Stories

### Register my business

As a business owner with the Business plan, I want to register my shop with its category, address, phone and hours, so that members can find it.

### Keep it current

As a business owner, I want to edit my business profile, so that members always see the right details.

## Scope

1. **Businesses** - register, read and edit the owner's business; one per owner.
2. **Owner entitlement** - members publishes entitlement changes; catalog hides businesses whose owner is no longer entitled to a business plan.
3. **Web** - `/comercio` (summary or call to action), `/comercio/registro`, `/comercio/perfil`.
4. **Data** - seed contributor, personal-data source (export and erase).

## Out of Scope

- Promotions (spec 14), counter devices (spec 18), admin moderation (spec 16).

## Expected Deliverable

1. A BUSINESS member registers "Panadería San Martín" in Restaurantes; a second registration → 409; a CUSTOMER member → 403 `business_plan_required`.
2. When that member's subscription is cancelled and its paid access ends, the business stops being visible at that moment (its promotion disappears from the feed of spec 15), and it comes back when they subscribe again.
3. Unit, integration and mocked e2e tests cover every status code and form validation.
