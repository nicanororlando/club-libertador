# Tasks: Categories and Seed Data

- [x] 1. Categories API `standard`
  - [x] 1.1 Write tests: defaults inserted only when empty, list order and cache header, create/rename (accent-insensitive uniqueness), reorder, delete in use → 409 (with a business document inserted directly), concurrency on `version`, admin-only routes
  - [x] 1.2 Implement the `categories` collection, indexes and defaults with `ReferenceDataSeeder`
  - [x] 1.3 Implement the routes of `api-spec.md`; update `openapi/v1.json`
  - [x] 1.4 Verify all tests pass
- [x] 2. Seed infrastructure `standard` ⚠️ Pending later spec: businesses/promotions seed (specs 13/14) — their contributors plug into `ISeedContributor` after `SeedOrder.Categories` (the `comercio@club.local` member id is published as `member:comercio`)
  - [x] 2.1 Write tests: route absent in `Production` (404), idempotent second run, contributor order, deterministic data
  - [x] 2.2 Set `ASPNETCORE_ENVIRONMENT` per environment in the `runtime` Terraform module; implement `ISeedContributor`, `SeedContext`, `seedRuns`, `POST /api/v1/admin/seed`, and the members and categories contributors (plus the local identities of the demo accounts when `DevAuth` is enabled; `ASPNETCORE_ENVIRONMENT` is already set by `infra/envs/n2a`)
  - [x] 2.3 Verify all tests pass
- [x] 3. Web and automation `standard`
  - [x] 3.1 Write tests for `/admin/categorias` (create, edit, move, delete, 409 message) and `src/services/categories.ts`; `api/categories.spec.ts`
  - [x] 3.2 Implement the admin page and the categories query
  - [x] 3.3 Verify the gates, the local seed run and the automation specs against the local stack (web gate passes: unit, mocked e2e, bundle)
    - Automation (2026-12-02): the local setup runs the seed (idempotent, 200) and `api/categories.spec.ts` passes on the local stack (member list `@smoke @readonly`, 401, non-admin 403, admin create / duplicate 409 / rename / delete / 404 on an `auto-` category from `dataFactory.category()`); automation gate green.
- [ ] 4. Update instructions with measured facts `light`
  - [x] 4.1 Record the local seed duration (first run about 0.9 s, a repeated run about 30 ms; in-process, local replica set)
  - [x] 4.2 Update `club-api.overview.instructions.md` (seed contributor pattern, environment names)
  - [x] 4.3 Verify the gate passes
