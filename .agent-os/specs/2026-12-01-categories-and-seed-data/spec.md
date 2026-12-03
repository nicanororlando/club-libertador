# Spec: Categories and Seed Data

> Created: 2026-12-01 · Status: Planning · Order: 12 · Model: per task (standard: 1, 2, 3 · light: 4) · Roadmap: Phase 2 › Categories; Seed data

## Overview

The catalog module starts with business categories (default set plus admin management) and a seed mechanism that fills local and n2a with synthetic members, businesses and promotions for demos and tests.

## User Stories

### Organized catalog

As a member, I want promotions grouped by familiar categories, so that I can filter what interests me.

### Manage categories

As an administrator, I want to create, rename, reorder and delete categories, so that the catalog matches the businesses in town.

### Realistic demo data

As the developer, I want one command to fill local or n2a with synthetic data, so that I can demo and test without real people's data.

## Scope

1. **Categories** - default set, `GET /api/v1/categories`, admin CRUD with reorder; deletion only when unused.
2. **Admin page** - `/admin/categorias`.
3. **Seed** - an admin-only, environment-gated, idempotent seed with per-module contributors.

## Out of Scope

- Businesses and promotions themselves (specs 13–14), which add their own seed contributors.

## Expected Deliverable

1. A fresh database has the ten default categories in order; an admin adds "Mascotas", moves it up, renames it, and can't delete a category used by a business (409).
2. `POST /api/v1/admin/seed` on local or n2a creates the synthetic data once (a second call changes nothing) and answers 404 in prod.
