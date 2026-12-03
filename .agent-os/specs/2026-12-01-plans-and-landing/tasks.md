# Tasks: Plans and Landing

- [x] 1. Plans reference data and API `standard`
  - [x] 1.1 Write tests: options validation, generic `ReferenceDataSeeder` (idempotent upsert, deactivation), `IPlanCatalog`, `GET /plans` (order, cache header, 429), anonymous registration
  - [x] 1.2 Implement the `Plans` options with DEC-001 defaults, `plans` collection and indexes, the seeder and `IPlanCatalog`
  - [x] 1.3 Implement `GET /api/v1/plans`; register it in `AnonymousEndpoints.cs`; update `openapi/v1.json`
  - [x] 1.4 Verify all tests pass
- [x] 2. Landing, plans page and pre-launch mode `standard`
  - [x] 2.1 Write unit tests per state (loading, error, list; trial shown only when available), pre-launch router (only landing and static pages, no `/api` calls), mocked e2e landing → plans → sign-in redirect, axe
  - [x] 2.2 Implement the landing sections and the plans page with copy in `src/data/es-AR/`
  - [x] 2.3 Implement `launchMode` in `config.ts` and the pre-launch router; SEO tags, Open Graph image, `robots.txt`
  - [x] 2.4 Verify the web gate passes
- [ ] 3. Automation `light`
  - [x] 3.1 Write `ui/landing.spec.ts`, `ui/plans.spec.ts`, `api/plans.spec.ts` with the technical-spec tags
  - [ ] 3.2 Run against the local stack; set `Plans__0__PriceArs` locally and confirm the page shows it after restart
    - The specs pass on the local stack (`ui/plans.spec.ts` asserts the page shows each price `GET /plans` returns). ⚠️ Pending owner: restart club-api with `Plans__0__PriceArs` set and rerun `ui/plans.spec.ts` (this run could not restart the shared API).
  - [x] 3.3 Verify all gates pass
