# Tasks: Business Profile

- [x] 1. Business entitlement events (members) `strong`
  - [x] 1.1 Write tests: `businessPlanUntil` for every branch (paid active open-ended, cancelled `accessUntil`, complimentary, CUSTOMER plan → null, max of branches), published only on change, after billing events, complimentary grant/end and deletion
  - [x] 1.2 Implement the computation, the `businessPlanUntil` field and the publication
  - [x] 1.3 Verify all tests pass
- [x] 2. Businesses API `standard`
  - [x] 2.1 Write tests: register (plan required, unknown category, second → 409), get (404, `visible` flag), edit (suspended → 409, version conflict), visibility at a time past `ownerBusinessPlanUntil` (`FakeTimeProvider`), event handler updates, `IBusinessDirectory`, personal-data export/erase, seed contributor
  - [x] 2.2 Implement `businesses`, indexes, services with the category `version` touch, `IBusinessDirectory`, the event handler, data source and seed (seed: 8 synthetic businesses owned by seeded members with a business plan, plus `comercio@club.local` and `premium@club.local` with one each, published as `business:{key}` for spec 14)
  - [x] 2.3 Implement the routes; update `openapi/v1.json`
  - [x] 2.4 Verify all tests pass
- [x] 3. Web and automation `standard`
  - [x] 3.1 Write tests for `/comercio` states, the shared business form (validation, hours per day, server errors to fields); mocked e2e; `api/business.spec.ts`, `ui/business-profile.spec.ts` — web unit tests and mocked e2e done (2026-12-02: `BusinessPages.test.tsx`, `e2e/business.spec.ts`); automation (2026-12-02): `api/business.spec.ts` passes locally (no plan → 403 `subscription_required`, CUSTOMER → 403 `business_plan_required`, unknown category and field validation → 400, register → 201, second → 409, edit, hidden and not editable once the BUSINESS complimentary access ends); `ui/business-profile.spec.ts` enabled (2026-12-02, desktop and mobile): "Mi comercio" → `/comercio` call to action → `/comercio/registro` (client errors on submit with focus on the first field, invalid phone, hours per day with "Domingo cerrado") → summary "Visible para los socios" → `/comercio/perfil` edit address → saved, axe on every page and state; the automation member without a business plan sees "Sumá tu comercio al club" and no "Mi comercio" (`@readonly`). The phone check runs in the form first, so the server's field errors are covered by the web unit tests and `api/business.spec.ts`
  - [x] 3.2 Implement `/comercio`, `/comercio/registro`, `/comercio/perfil`, "Mi comercio" navigation
  - [x] 3.3 Verify the gates and the automation specs against the local stack — web gate passes; `api/business.spec.ts` and `ui/business-profile.spec.ts` pass against the local stack (2026-12-02); automation gate passes
