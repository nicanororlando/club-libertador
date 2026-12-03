# Technical Spec: Account and Legal

## Requirements

### club-api

Routes: see `api-spec.md`.

- **Export**: `PersonalDataExporter` (members module) calls every registered `IPersonalDataSource` (spec 02 contract) with the member id and returns `{ generatedAt, sections: { members, billing, catalog?, redemption? } }`. Each module implements its source in its own folder; members never references the other modules. Sources added by later specs: catalog (spec 13/14: business, promotion), redemption (specs 17–19: credentials history, redemptions as member, devices).
- **Deletion** (`AccountDeletionService`): in one transaction, `deletionRequestedAt = now` on the member and outbox `MemberDeletionRequested(memberId)`; from then on the member resolution middleware answers 401 `account_deleted` for that subject. The handler (members) runs, in order and idempotently, recording each step in `memberDeletions`:
  1. every `IPersonalDataSource.EraseAsync(memberId)` (billing cancels the Mercado Pago preapproval and anonymizes payments; catalog deletes the business, its promotion and Cloudinary image; redemption anonymizes redemptions — `memberId` and code replaced by `deleted` — and deletes credentials and devices of the member's business);
  2. Auth0 `DELETE /api/v2/users/{sub}` (spec 07 client);
  3. write a `deletedSubjects` tombstone for the Auth0 subject (spec 07 schema), delete the member document and publish `MemberDeleted(memberId)` (same transaction).
  Any step failing is retried by the outbox; after the final retry an error alert fires (runbook in `docs/runbooks/account-deletion.md`).
- `memberDeletions`, `members.deletionRequestedAt`: see `database-schema.md`.

### web

- `/terminos`, `/privacidad`: static pages from `src/data/es-AR/legal.ts` (sections with headings; last-updated date). Privacy policy covers the data in `security.md` §3, purposes, retention, rights (access, rectification, deletion), the AAIP as the control authority, and contact `nicanororlando@gmail.com`.
- Footer links: Términos, Privacidad, Botón de baja (spec 09).
- `/cuenta` (`session`): name and email (read-only, edited in the identity provider), "Descargar mis datos", "Eliminar mi cuenta" (dialog explaining the consequences, typed confirmation `ELIMINAR`, then sign-out and a farewell page `/cuenta/eliminada`).
- Unit tests per state; mocked e2e for export and delete.

### Automation

- `ui/legal.spec.ts` (`@smoke @readonly`): both pages render, axe. `api/account.spec.ts` (`@regression @backend`, local and n2a only): `dataFactory.member()` creates a throwaway Auth0 database user through the Management API with an automation-only M2M client (`AUTOMATION_AUTH0_MGMT_CLIENT_ID`/`_SECRET` in `automation-n2a`, scopes `create:users delete:users`, n2a tenant only), signs it in, exports, deletes; then `GET /users/me` → 401. Spec 11 and later reuse `dataFactory.member()`.

## Delivery

- New automation secrets in `automation-n2a`: `AUTOMATION_AUTH0_MGMT_CLIENT_ID`, `AUTOMATION_AUTH0_MGMT_CLIENT_SECRET` (n2a tenant only; this spec adds the M2M client to the `infra/modules/auth0` module for n2a only). Names added to `delivery.md`.

## Affected Components

- infra: automation M2M client in the n2a Auth0 tenant.
- club-api (members, billing sources), web (legal and account pages), automation. Catalog and redemption sources are added by their own specs (13, 14, 17, 18) as a requirement listed there.

## Existing Pattern Reuse

- `IPersonalDataSource` from spec 02; Auth0 management client from spec 07; Mercado Pago client from spec 09.

## Security

- Cites `security.md` §3. Abuse cases → mitigations, each tested: deleting someone else → impossible (route on `me` only); CSRF-style forced deletion → bearer token + typed confirmation body; deleted member's old access token reused → 401 `account_deleted` immediately; partial deletion → per-step record and retries, alert on failure; export flood → 3/hour.

## Open Questions

- The owner must review the legal texts before go-live (spec 23 checklist); the spec ships a draft marked "Borrador" on n2a.
