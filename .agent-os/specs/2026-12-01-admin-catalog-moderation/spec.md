# Spec: Admin Catalog Moderation

> Created: 2026-12-01 · Status: Planning · Order: 16 · Model: per task (standard: 1, 2 · light: 3) · Roadmap: Phase 2 › Admin: catalog moderation

## Overview

Administrators moderate the catalog: edit, suspend or reactivate businesses (suspension hides their promotion and, later, revokes their counter devices), create a promotion on behalf of a business, edit or remove any promotion and its image, and see catalog stats on the dashboard.

## User Stories

### Suspend a business

As an administrator, I want to suspend a business that breaks the rules, so that its promotion disappears at once and it can't publish until I reactivate it.

### Help a business

As an administrator, I want to create or fix a business's promotion on its behalf, so that owners who struggle with the app still take part.

## Scope

1. **Businesses admin** - list (status, search), detail, edit, suspend, activate; publishes suspension events.
2. **Promotions admin** - list (status, business), create for a business, edit, delete, image upload.
3. **Stats** - catalog stats card on `/admin`.
4. **Web** - `/admin/comercios`, `/admin/promociones`.

## Out of Scope

- Categories admin (spec 12), redemption report (spec 19).

## Expected Deliverable

1. An admin suspends a seeded business on n2a: its promotion leaves the feed and the owner sees "Comercio suspendido"; activating restores both.
2. An admin creates a promotion for a business without one; creating a second → 409 `promotion_already_active`.
3. The dashboard shows total businesses, visible businesses and visible promotions.
