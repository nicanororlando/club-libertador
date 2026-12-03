# Spec: Delivery Pipeline

> Created: 2026-12-01 · Status: Planning · Order: 06 · Model: per task (strong: 2, 3 · standard: 1 · light: 4, 5) · Roadmap: Phase 0 › Delivery pipeline

## Overview

Build once per commit and deliver it: `deploy.yml` builds, scans and publishes the web bundle and the API image, applies n2a infrastructure, deploys and verifies n2a; `promote.yml` promotes the same version to prod after approval (backend guarded until go-live). Also the repository settings, dashboards, alerts and runbooks.

## User Stories

### Merge and it's on n2a

As the developer, I want every merge to `main` deployed to n2a and verified automatically, so that I always know the state of the integration environment.

### Approved promotion and rollback

As the owner, I want to promote a verified version to prod with one approval, and roll back the same way, so that releases are safe and repeatable.

## Scope

1. **deploy.yml** - security gates → build/publish (web OCI artifact, API image, SBOM, provenance) → infra apply n2a → deploy n2a → automation `@smoke|@regression` → ZAP baseline.
2. **promote.yml** - lean mode: check → approval → deploy prod (backend guarded by `PROD_BACKEND_ENABLED`) → automation `@readonly`; rollback input.
3. **Repository settings** - protected `main`, required checks, environments `n2a`, `prod`, `automation-n2a`, `automation-prod`, secrets and variables by name.
4. **Observability** - Grafana Cloud dashboards and alert rules as code, deploy markers, runbooks.

## Out of Scope

- Applying prod infrastructure and the prod go-live (spec 23).

## Expected Deliverable

1. A merge to `main` ends with n2a serving the new SHA (`/api/health` version) and green automation and ZAP jobs.
2. `promote.yml` with `target=prod` waits for approval; with `PROD_BACKEND_ENABLED` unset it applies only the prod edge, deploys the web bundle in pre-launch mode and runs `@readonly` checks without `@backend`; with `rollback: true` and a previous version it redeploys that version.
3. The Grafana dashboard shows n2a requests, latency and errors with deploy markers, and a test alert reaches the owner's email.
