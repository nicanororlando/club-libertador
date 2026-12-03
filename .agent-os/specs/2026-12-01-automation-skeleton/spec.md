# Spec: Automation Skeleton

> Created: 2026-12-01 · Status: Planning · Order: 03 · Model: per task (standard: 1, 2 · light: 3, 4) · Roadmap: Phase 0 › Skeleton: automation (automation-playwright)

## Overview

Create the `automation` component: one Playwright + TypeScript suite that checks the UI and API of local, n2a and prod, with production-safety guards, starter smoke and security specs, a k6 script and the CI gate.

## User Stories

### Verify any environment

As the developer, I want `TARGET_ENV=n2a npx playwright test` to tell me whether n2a works, so that every deploy is verified the same way.

## Scope

1. **Scaffold** - the profile's Skeleton steps 1–7 (`.github/stacks/automation-playwright/profile.md`) with the environments in `automation.overview.instructions.md`.
2. **Starter specs** - `api/health.spec.ts`, `ui/home.spec.ts`, `security/headers.spec.ts`.
3. **Performance** - `perf/health.js` (k6).
4. **Workflows** - `automation-ci.yml` (gate) and the reusable `automation.yml` (runner, used by spec 06).

## Out of Scope

- The `setup` (sign-in) project and flow specs: added by spec 07 and every later feature spec.
- Creating GitHub Environments and secrets (spec 06).

## Expected Deliverable

1. With `web` (`npm run dev`) and `club-api` running locally, `npx playwright test` passes all starter specs on `ui-desktop`, `ui-mobile`, `api` and `security`.
2. `TARGET_ENV=prod npx playwright test` refuses any test without `@readonly` (guard test proves it).
3. The gate passes locally and in `automation-ci.yml`.
