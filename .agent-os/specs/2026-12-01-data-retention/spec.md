# Spec: Data Retention

> Created: 2026-12-01 · Status: Planning · Order: 22 · Model: per task (standard: 1 · light: 2) · Roadmap: Phase 4 › Data retention

## Overview

Apply the retention periods of `security.md` §3 automatically: anonymize old redemptions, delete expired payment records, clean dead push subscriptions and stale pending deletions, and document every period in one table.

## User Stories

### Keep only what's needed

As the club, I want personal data deleted or anonymized when its period ends, so that we comply with Ley 25.326 without manual work.

## Scope

1. **Retention policy table** - in `security.md` §3, one row per data set.
2. **Retention jobs** - a nightly job per module implementing its rows.
3. **Monitoring** - metrics and an alert when a job fails or deletions are stuck.

## Out of Scope

- Backups' retention (platform settings, spec 23).

## Expected Deliverable

1. With `FakeTimeProvider` tests, redemptions older than 24 months lose their member identity but keep business, promotion and date; payment records older than 10 years are deleted.
2. On n2a, the nightly job runs once (job lock) and reports counts in the logs and metrics.
3. `security.md` §3 lists every collection with personal data and its period.
