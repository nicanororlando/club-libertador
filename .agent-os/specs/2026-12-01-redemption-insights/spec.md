# Spec: Redemption Insights

> Created: 2026-12-01 · Status: Planning · Order: 19 · Model: per task (standard: 1, 2 · light: 3) · Roadmap: Phase 3 › Business analytics; Admin: redemption report

## Overview

Business owners see how their promotion performs (views and redemptions over time) and administrators get the redemption report with filters, a CSV export and today's count on the dashboard.

## User Stories

### Is my promotion working?

As a business owner, I want to see views and redemptions of my promotion today, this week and this month, so that I know whether the club brings customers.

### Platform activity

As an administrator, I want a list of redemptions filtered by dates and business, and a CSV, so that I can follow activity and answer businesses.

## Scope

1. **Owner analytics** - `GET /api/v1/businesses/me/analytics` and the cards and 30-day chart on `/comercio`.
2. **Admin report** - paged list, filters, CSV export, `/admin/canjes`.
3. **Dashboard** - "Canjes de hoy" card.

## Out of Scope

- Impression analytics beyond views (mission), per-member history for owners (privacy).

## Expected Deliverable

1. With seed data on n2a, an owner sees views and redemptions (today, 7 days, 30 days) and a daily chart; "today" follows Buenos Aires time.
2. An admin filters redemptions by a date range and business and downloads the CSV.
3. The dashboard shows today's redemptions.
