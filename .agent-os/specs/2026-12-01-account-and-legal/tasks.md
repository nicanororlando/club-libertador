# Tasks: Account and Legal

- [x] 1. Export and deletion in club-api `strong`
  - [x] 1.1 Write tests: exporter aggregates every registered source (members, billing); deletion request (confirmation 400, 409 in progress, 401 `account_deleted` afterwards), handler steps in order, idempotent retries, tombstone written, Mercado Pago cancel, Auth0 delete, rate limits (billing is a test source until spec 09; the Mercado Pago cancel test comes with the billing source)
  - [x] 1.2 Implement `IPersonalDataSource` for members and billing, `PersonalDataExporter`, `memberDeletions`, `deletionRequestedAt` (billing source added with spec 09: export of subscriptions and payments; erase cancels open Mercado Pago preapprovals and anonymizes the records; `AccountTests` now runs the real billing and catalog sources, with Mercado Pago in memory) ⚠️ Local substitute: the cancel is verified against the in-memory and fake gateways; the real preapproval cancel is in spec 09's n2a sandbox checklist
  - [x] 1.3 Implement `AccountDeletionService` and its outbox handler; runbook `docs/runbooks/account-deletion.md` and the stuck-deletion alert (runbook in `services/club-api/docs/runbooks/`; signals: the outbox give-up error log and `club_api.outbox.handler_failures{event.type="MemberDeletionRequested"}`) Alert rule `account-deletion-failures` added to `infra/modules/observability` (2026-12-02: that counter plus the members retention job's `Account deletion incomplete for more than 24 hours` / `Account deletion overdue` logs; runbook `docs/runbooks/account-deletion-failures.md` pointing to the club-api procedure) ⚠️ Pending owner: live with the first n2a apply (paused) and prod go-live
  - [x] 1.4 Implement the routes; update `openapi/v1.json`
  - [x] 1.5 Verify all tests pass
- [x] 2. Web `standard`
  - [x] 2.1 Write tests for `/terminos`, `/privacidad`, `/cuenta` (export download, delete dialog with typed confirmation), `/cuenta/eliminada`; mocked e2e export and delete
  - [x] 2.2 Implement the legal pages (draft texts marked "Borrador"), footer links, the account page and "Mi cuenta" in the profile menu
  - [x] 2.3 Verify the web gate passes
  - ✔ Re-verified against the published contract (2026-12-02): generated types replace the hand-written ones; 400 `confirmation_required` and 409 `deletion_in_progress` are explained in the dialog; any bearer 401 `account_deleted` signs out to `/cuenta/eliminada` (Auth0 and local) instead of signing in again
- [x] 3. Automation `standard`
  - [x] 3.1 Write `dataFactory.member()` tests (creates and deletes a throwaway Auth0 user) and add the n2a-only automation M2M client to `infra/modules/auth0`
    - `dataFactory.member()` (`fixtures/dataFactory.ts`): locally a DevAuth sign-up, on n2a an Auth0 user through the automation Management API client (already in `infra/modules/auth0`, `automation_management`) signed in with Universal Login; deleted through `DELETE /users/me` (plus the Auth0 user as a backstop). ⚠️ Pending owner: `AUTOMATION_AUTH0_MGMT_CLIENT_ID`/`_SECRET` and the new `AUTOMATION_AUTH0_MGMT_DOMAIN` (canonical tenant domain) in `automation-n2a`; add the domain variable to `delivery.md`.
  - [x] 3.2 Write `ui/legal.spec.ts` and `api/account.spec.ts`
  - [x] 3.3 Verify against the local stack (`TARGET_ENV=local`) ⚠️ Local substitute: throwaway members from the DevAuth sign-up; none left behind after the run
