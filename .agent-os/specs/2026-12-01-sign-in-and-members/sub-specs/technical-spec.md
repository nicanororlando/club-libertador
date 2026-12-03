# Technical Spec: Sign-in and Members

## Requirements

### Auth0 (`infra/modules/auth0`, provider `auth0`)

- Tenants: `clublibertador-n2a` (serves n2a and local) and `clublibertador` (prod, planned only until spec 23). Custom domains `auth.n2a.clublibertador.com` / `auth.clublibertador.com` (CNAME in the `edge` module).
- Connections: `Username-Password-Authentication` (password policy `good`, min 10, history 5, breached-password detection, brute-force protection, email verification email in Spanish), `google-oauth2`, `email` (passwordless one-time code, 6 digits, 5 min). Universal Login (`enabled_locales = ["es"]`), branding colors from `design-system.md`.
- API (resource server): identifier `https://{host}/api`, RS256, access token lifetime 600 s, `allow_offline_access`.
- SPA applications: `web` (callbacks `https://{host}/callback`, logout/web origins `https://{host}`), and on the n2a tenant `web-local` (`http://localhost:5173`). Refresh token rotation, absolute lifetime 30 days, idle 7 days.
- M2M application `club-api-management` with Management API scopes `read:users update:users delete:users`.
- Post-login Action `club-claims`: adds `https://clublibertador.com/email`, `/email_verified`, `/name`, `/mfa` (true when `event.authentication.methods` includes `mfa`) to the access token; when `event.user.app_metadata.admin === true`, `api.multifactor.enable("any", { allowRememberBrowser: false })`. MFA factors: OTP and email.
- Secrets by name: `AUTH0_TF_CLIENT_ID/SECRET` (Terraform), `AUTH0_MGMT_CLIENT_ID/SECRET` (club-api).

### club-api: members module

Data: see `database-schema.md`.

- **Entitlements** (`Members.Public.IEntitlements`, the single source for every module):
  - `entitled = subscription.status ∈ {ACTIVE, PAST_DUE} || (subscription.status == CANCELLED && accessUntil > now) || complimentary.until > now`
  - `effectivePlan = ` the subscription's plan when the paid branch holds, else `complimentary.plan` when complimentary holds, else `null`.
- **Member resolution** (`MemberResolutionMiddleware`, after authentication, every authenticated `/api` request): `find({ authSubject })` with the entitlement projection; when absent, check `deletedSubjects` (spec 10 tombstones → 401 `account_deleted`), otherwise insert the member and `MemberCreated(memberId)` to the outbox in one transaction (a duplicate-key race re-reads the winner). Then a conditional `$set` when email, verified flag or name differ. Members with `deletionRequestedAt` set → 401 `account_deleted`. Populates `ICurrentUser` with `MemberId`, `EffectivePlan`, `Entitled`, `IsAdmin`, `EmailVerified`, `MfaSatisfied`.
- **Policies** (`Infrastructure/Auth/Policies.cs`): `Member` (member resolved and email verified), `MemberUnverified` (member resolved), `Subscriber` (`Member` and (`Entitled` or `IsAdmin`)), `Business` (`Member`, `Entitled`, plan ∈ {BUSINESS, PREMIUM}), `Admin` (`Member`, `IsAdmin`, `MfaSatisfied`; otherwise 403 `mfa_required`). Failure codes: `email_not_verified`, `subscription_required`, `business_plan_required`, `admin_required`, `mfa_required`.
- `IMemberDirectory` (public): `GetAsync(memberId)` → summary (id, email, displayName, effective plan, entitled), `GetManyAsync(ids)` (≤ 100).
- **Auth0 Management client** (`Infrastructure/Http/Auth0ManagementClient`): typed client with client-credentials token cache, standard resilience (no retry on POST), maps failures to 503 `identity_unavailable`. Operations: send verification email, set `app_metadata.admin`, delete user (spec 10).
- **Admin bootstrap**: when `BOOTSTRAP_ADMIN_EMAIL` is set and no admin exists, a hosted job (every 5 min, job lock) grants admin to the verified member with that email (if present), via `AdminRoleService` (also used by spec 11): `isAdmin=true` + outbox `AdminRoleChanged(memberId, true)`; its handler sets Auth0 `app_metadata.admin`. Logged to the `audit` category.

### Routes

Routes: see `api-spec.md`.

### web

- `@auth0/auth0-react`: `domain`/`clientId`/`audience` from `/config.json`, `useRefreshTokens: true`, `cacheLocation: 'memory'`, `useRefreshTokensFallback: true`, `authorizationParams.ui_locales = 'es'`; `/callback` route restores `appState.returnTo`.
- `http.ts`: every call declares an auth mode — `bearer` (default for `/api/v1/**`: `Authorization: Bearer` from `getAccessTokenSilently()`), `device` (cookie only, `credentials: 'same-origin'`, used by spec 18) or `none` (anonymous routes). Only `bearer` 401s trigger `onUnauthorized` (clear the query cache, `loginWithRedirect({ appState: { returnTo } })`); `device` and `none` 401s are returned to the caller as `ApiError`. `403 mfa_required` → re-login.
- `features/session`: `useMe()` (`['session','me']`, stale 5 min), sign-in button ("Ingresar") with options hint, sign-out, `RequireAccess` guards for `session`, `subscriber`, `business`, `admin` (redirects: anonymous → sign-in; not entitled → `/planes`; unverified → `/verificar-email`).
- Navigation: anonymous → Inicio, Planes, Ingresar; member → Inicio, Credencial, Membresía (+ Mi comercio with a business plan, + Admin for admins); profile menu → Salir. Each item appears once its route exists (specs 09, 10, 13, 17 add theirs; spec 10 adds "Mi cuenta").
- `/verificar-email` page: explanation, "Reenviar email" (60 s cooldown), "Ya verifiqué" (refreshes the token with `cacheMode: 'off'` and `useMe`).
- CSP in `public/_headers` and the dev server: add `https://auth.{host}` to `connect-src` and `frame-src`.
- The error reporter posts to `/api/v1/client-errors` (spec 06 dependency).

### Automation

- `setup/auth.setup.ts` (`@readonly`): Universal Login with `AUTOMATION_USER`/`AUTOMATION_PASSWORD` → `.auth/state.json`; `READONLY_AUTH_ALLOWLIST` = the tenant's `/u/login`, `/oauth/token`, `/authorize` URLs.
- `ui/sign-in.spec.ts` (`@smoke @readonly @backend`): sign in, name shown, sign out. `api/me.spec.ts` (`@smoke @readonly @backend`): 200 with the envelope; 401 without a token.

## Affected Components

- infra (infra-terraform): `modules/auth0`, CNAMEs in `edge`.
- club-api (net-services): members module, auth policies, Auth0 management client, client-errors.
- web (web-react): session feature, guards, navigation, verify-email page.
- automation: setup project and specs.

## Existing Pattern Reuse

- `ICurrentUser`, outbox, rate limiter and job lock from spec 02; route `access` field from spec 01 becomes the guards. The entitlement rule is defined once here and consumed by every later spec through `IEntitlements` and the policies.

## Security

- Cites `security.md` › Account takeover, Forged or replayed tokens, Stale or escalated privileges. Abuse cases → mitigations, each with a test: token with another audience → 401; `email_verified=false` calling a `Member` route → 403; client-sent plan or role (body/header) ignored → entitlement from DB only; admin without the MFA claim → 403 `mfa_required`; verification email flood → 429; client-errors flood or oversized body → 429/413; member creation race (two parallel first requests) → one member (unique `authSubject`, integration test).
- Personal data: email and name stored (`security.md` §3); never logged (ids only).

## Delivery

- `delivery.md` changes: the n2a Auth0 tenant also serves local (separate `web-local` app, synthetic users only); prod keeps its own tenant. Add `AUTH0_MGMT_CLIENT_ID`, `AUTH0_MGMT_CLIENT_SECRET` (secret, club-api), `AUTOMATION_USER`/`AUTOMATION_PASSWORD` users created in each tenant by Terraform with a generated password stored only in GitHub secrets.
- Metrics: `members_created_total`, `auth_denied_total{code}`.

## Instruction Impact

### After implementation

- `club-api.overview.instructions.md`: the policies table and the entitlement rule location; `web.overview.instructions.md`: the session feature, guards and route `access` values.

## External Dependencies

- **@auth0/auth0-react**: SPA sign-in with PKCE and refresh-token rotation · MIT · maintained by Auth0.
- **Terraform provider auth0/auth0**: tenant as code · MPL-2.0 · maintained.

## Open Questions

- Confirm the Auth0 free plan includes a custom domain; without it, silent authentication after a page reload depends on third-party cookies and the fallback must be decided (never `localStorage` tokens).
