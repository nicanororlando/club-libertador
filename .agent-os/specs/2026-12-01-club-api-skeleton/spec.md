# Spec: Club API Skeleton

> Created: 2026-12-01 · Status: Planning · Order: 02 · Model: per task (strong: 2, 3 · standard: 1 · light: 4, 5) · Roadmap: Phase 0 › Skeleton: club-api (net-services)

## Overview

Create `club-api` at `services/club-api`: a .NET 10 modular monolith with the four empty modules, the shared building blocks every feature reuses (envelope, errors, paging, current user, outbox, rate limits, job lock), Auth0 token validation and `/api/health`.

## User Stories

### Health check

As the operator, I want `GET /api/health` to report the status and version, so that probes and automation can verify a deployment.

### Safe foundation

As the developer, I want authentication, errors, paging, events and module boundaries enforced from day one, so that features can't bypass them.

## Scope

1. **Scaffold** - the profile's Skeleton steps 1–7 (`.github/stacks/net-services/profile.md`) plus `dotnet new gitignore`.
2. **Modules** - `Modules/{Members,Billing,Catalog,Redemption}` with `Public/`, NetArchTest boundary tests per `architecture.md`.
3. **Shared** - envelope, error mapping, paging, correlation id, `ICurrentUser`, outbox + dispatcher, MongoDB rate limiter, job lease lock, security headers, origin-secret check.
4. **Auth** - JWT bearer validation against Auth0 with a fallback policy.
5. **Health and contract** - `/api/health`, committed OpenAPI document with a drift test.

## Out of Scope

- Any business endpoint (later specs), members and entitlements (spec 07), Auth0 tenant setup (spec 07).

## Expected Deliverable

1. `dotnet run` in `services/club-api` with `docker compose up mongo` answers `GET http://localhost:5080/api/health` → `200 { "status": "UP", "version": "local" }` (the delivery health contract, outside the envelope) with the security headers.
2. A request to any other `/api` path without a token → `401` with the error envelope.
3. The validation gate passes locally and in `club-api-ci.yml`, with the boundary tests and coverage ≥ 80%.
