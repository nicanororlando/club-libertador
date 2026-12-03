# Technical Spec: Admin Members

## Requirements

### club-api (members module, feature `Admin`)

All routes: policy `Admin` (spec 07: admin + MFA claim), rate `default`; every route can also return 401, 403 `admin_required`/`mfa_required`, 429.

Routes: see `api-spec.md`.

- `AdminMemberSummary`: `{ id, email, displayName, plan, entitled, subscriptionStatus, complimentaryUntil, isAdmin, createdAt }` (admin endpoints may return email: the explicit privacy exception for operators). `AdminMemberDetail` adds `{ subscription, complimentary, trialUsed, emailVerified }`.
- Complimentary grant: `complimentary = { plan, until: max(now, current until) + months (calendar, business time zone), grantedBy }`; atomic update with `version`. Paid subscription untouched (DEC-001).
- Search: `nameKey` and `emailLower` (lowercased, accents removed) with an anchored, escaped regex prefix; fields and indexes in `database-schema.md`.
- Admin role: `AdminRoleService` (spec 07) — DB flag + outbox `AdminRoleChanged` → Auth0 `app_metadata.admin`; revoke also takes effect immediately on the API (flag read per request).
- Audit: `ILogger` category `Audit` with `action`, `actorMemberId`, `targetMemberId`, correlation id; no emails or names.

### web (admin area, lazy chunk)

- `/admin` layout (`admin` access) with side navigation (Resumen, Socios; later specs add Comercios, Promociones, Categorías, Canjes) collapsing to a menu on mobile.
- `/admin` dashboard: stat cards, each loading and failing independently (`ErrorBoundary` per card) so later specs add their cards.
- `/admin/socios`: search box (debounced 300 ms), status filter, table with paging (`offset`/`limit`, "Cargar más" on mobile), row → detail drawer with subscription, complimentary access form (months 1–24, plan select), end complimentary, admin toggle with confirm dialogs.
- A reusable `DataTable` primitive (sortable headers, empty/loading/error states, keyboard accessible) in `src/components/ui/` for every admin list.

### Automation

- **Admin automation account (n2a only), provisioned once in this spec's first task and documented in `docs/runbooks/automation-accounts.md`:** Terraform (`infra/modules/auth0`, n2a) creates the database user `automation-admin@clublibertador.com` with a generated password stored only in `automation-n2a`; the owner signs in as that user once, enrolls the OTP factor and stores its base32 seed as `AUTOMATION_ADMIN_TOTP_SECRET`; the owner (first admin) grants it admin from `/admin/socios`. `fixtures/test.ts` gains an `adminPage`/`adminRequest` fixture that signs in and answers the OTP challenge with `otplib`.
- `api/admin-members.spec.ts` (`@regression @backend`): a non-admin gets 403 on `/admin/members`; the admin account lists members, grants and ends complimentary access on a `dataFactory.member()` (spec 10).
- `ui/admin-members.spec.ts` (`@regression @backend`): search, grant, axe on the admin pages.

## Affected Components

- club-api (members module), web (admin area), automation.

## Existing Pattern Reuse

- `AdminRoleService` and Auth0 client from spec 07; paging from spec 02. `DataTable` is the first admin list and is reused by specs 12, 16, 19.

## Security

- Cites `security.md` › Stale or escalated privileges and §2 Privileged access. Abuse cases → mitigations, each tested: non-admin or admin without MFA → 403; self-revocation lockout → 409; regex injection in `q` → escaped and anchored; mass assignment of `isAdmin` through another route → explicit request models; admin action without trace → audit log entry asserted in tests.

## Delivery

- New automation secrets in `automation-n2a`: `AUTOMATION_ADMIN_USER`, `AUTOMATION_ADMIN_PASSWORD`, `AUTOMATION_ADMIN_TOTP_SECRET` (names added to `delivery.md`). Prod automation never uses an admin account.

## External Dependencies

- **otplib** (automation, dev): TOTP codes for the admin fixture · MIT · maintained.
