---
applyTo: "automation/**"
---

# automation — Stack Overview (`automation-playwright`)

One Playwright + TypeScript suite for the UI and API of every environment. It complements, and doesn't replace, the components' unit, integration, and mocked e2e tests. Environment model: `.agent-os/product/delivery.md`.

## Commands

Run from `automation`. Set the target with `TARGET_ENV=n2a` (bash) or `$env:TARGET_ENV='n2a'` (PowerShell); the default is `local`.

```bash
npm ci && npx playwright install chromium
npx playwright test                                   # local: everything; needs the stack running with real APIs (web: npm run dev)
TARGET_ENV=n2a npx playwright test --grep "@smoke|@regression"
TARGET_ENV=prod npx playwright test                   # prod: only @readonly tests run (enforced by config)
TARGET_ENV=prod npx playwright test --grep @readonly --grep-invert @backend   # prod before go-live (web only)
npx playwright test --project=api                     # one project
npx playwright test --project=guards                  # read-only guard tests (local only, self-contained)
npm run lint && npm run typecheck && npm run format:check && npx playwright test --list   # gate
```

Measured (2026-12-02): gate ≈ 14 s; `--list` = 154 tests in 40 files on local (including 17 guard tests; 2026-12-03), 137 in 38 files on n2a, 52 in 26 files on prod (11 in 6 files before go-live, `--grep-invert @backend`); guard tests ≈ 6 s, also run by `automation-ci.yml`; the full local run against `web` + `club-api` (142 passed, 5 skipped, no flakes, with `ui/preferences.spec.ts`; earlier, a discovery target that the capacity seed's repeated titles broke and a pairing wait too short for the shared rate limit were fixed) takes ≈ 15 min, mostly waiting for the `sensitive` rate limit (throwaway members' sign-ups and counter-phone pairings) and for a new owner's access to reach the feed. `package-lock.json` is committed; if a user-level npm config sets `save=false`, install with `--save` or npm won't write the lockfile.

### k6 (`perf/`)

k6 is a standalone binary, not an npm dependency: install it with `winget install k6` / `brew install k6`, or download the official release zip from `github.com/grafana/k6/releases` and verify it against the release's `checksums.txt`. Variables go on the command line (`-e`), never in a file; the scripts throw on a prod `BASE_URL` (`perf/lib/target.js`).

```bash
k6 run --vus 10 --duration 30s -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... perf/discovery.js   # local smoke
k6 run -e DURATION=30s -e BASE_URL=http://localhost:5173 perf/health.js                                          # local smoke
k6 run -e VUS=3 -e DURATION=1m -e REFRESH_SECONDS=6 -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... perf/credential.js
k6 run -e VUS=3 -e DEVICES=2 -e DURATION=1m -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... perf/redemption.js
k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e EDGE_ACCESS_HEADER=... -e EDGE_ACCESS_TOKEN=... perf/discovery.js
k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e OWNER_TOKENS=... -e EDGE_ACCESS_HEADER=... -e EDGE_ACCESS_TOKEN=... perf/redemption.js
k6 run -e VUS=50 -e DURATION=2m -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... [-e SEED_PROFILE=capacity] perf/suite.js   # local capacity smoke
k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e OWNER_TOKENS=... -e EDGE_ACCESS_HEADER=... -e EDGE_ACCESS_TOKEN=... [-e SEED_PROFILE=capacity -e ADMIN_TOKEN=...] perf/suite.js
```

- `perf/suite.js` (spec 23, the capacity suite): one run with four scenarios over `VUS` (200) × `DURATION` (10 min): `browse` 60% (the discovery iteration), `credential` 25% (a refresh every `REFRESH_SECONDS`), `me` 10% (`GET /users/me` with think time) and `redemption` 5% (a credential redeemed at a phone every `ITERATION_SECONDS`, QR and words alternately); thresholds feed, category, search, detail and me p95 < 500 ms, credential and redeem p95 < 300 ms, failures < 1% per scenario (`http_req_failed{scenario:…}`; setup requests and retried 429s don't count), checks > 99%. Members are taken in turns per scenario iteration so each stays under its limits: redemption needs one member per VU, credential one per 4 VUs, browse and me share all of them, so 200 VUs need at least 22 `ACCESS_TOKENS` (setup fails otherwise); locally the missing members are throwaway `auto-k6-…@example.com` accounts (sign-up, complimentary CUSTOMER access from `LOCAL_ADMIN`, default `admin@club.local`) deleted in teardown, and phones are one per 3 redemption VUs. `SEED_PROFILE=capacity` first runs the admin seed (local, or n2a with an admin `ADMIN_TOKEN`; idempotent, 10,000 members, 150 businesses, 140 promotions, 50,000 redemptions)
- `perf/lib/flows.js`: the shared member flows (browse, credential, pairing, redeem at the counter, unpair) with the request names and checks the thresholds use

- `perf/discovery.js` (spec 15): feed, category, search and detail per iteration with think time (`THINK_TIME`, 2 s); default 200 VUs × 10 min; thresholds p95 < 500 ms per request kind (`name` tag), failures < 1%. Locally it signs in the entitled demo accounts (`LOCAL_ACCOUNTS`) through the local identity provider; elsewhere it takes `ACCESS_TOKENS` of entitled synthetic members. The API allows 300 requests per minute per member, and one VU makes about 30, so pass at least one token per 10 VUs
- `perf/credential.js` (spec 17): each VU is one member keeping `/credencial` open, renewing every `REFRESH_SECONDS` (25, like the app; at least 5, because the API issues 12 credentials per minute per member), starting at a random point; default `VUS` 200 × `DURATION` 10 min; threshold p95 < 300 ms, failures < 1%. It needs one member token per VU (setup fails otherwise), so locally the three entitled demo accounts allow 3 VUs
- `perf/redemption.js` (spec 18): setup pairs `DEVICES` (50) synthetic counter phones with the owners' businesses (`OWNER_TOKENS`, locally `LOCAL_OWNERS` comercio and premium `@club.local`; their promotions must have no redemption limit) and teardown unpairs them; each VU (one member per VU, default `VUS` 50) issues a credential and a phone redeems it, alternately by QR and by words, every `ITERATION_SECONDS` (6); threshold redemption p95 < 300 ms (the verify SLO), failures < 1%. Pairing allows 5 per minute per IP (50 phones ≈ 10 min of setup), an owner creates 10 pairing codes per hour, a business holds 20 phones and a phone redeems 30 per minute (setup checks one phone per 3 VUs)
- `perf/lib/accounts.js`: the member and owner tokens (`ACCESS_TOKENS`/`OWNER_TOKENS`, or the local demo accounts signed in once each), the local throwaway members of the suite, and the `Retry-After` retry of the per-IP limited routes
- `perf/health.js`: `GET /api/health` at a constant 4 requests per second (`RATE`, `DURATION`), because the route allows 300 per minute per IP and a run comes from one IP; p95 < 300 ms
- Measured locally (2026-12-02, Development build, seed data, 0% failures): discovery (10 VUs × 30 s) p95 feed 48 ms, category 23 ms, search 20 ms, detail 27 ms; health p95 16 ms; credential (3 VUs × 1 min, refresh 6 s) p95 35 ms; redemption (3 VUs, 2 phones × 1 min) p95 58 ms. Capacity suite locally (2026-12-02, 50 VUs × 2 min: browse 30, credential 13, me 5, redemption 2; 6 members, 3 of them throwaway; 1 phone; capacity seed without its redemptions, see Common issues), the better of two clean runs: p95 feed 66 ms, category 61 ms, search 72 ms, detail 71 ms, me 64 ms, credential 76 ms, redeem 102 ms, 0% failures; a first run while the machine was busy reached p95 165–236 ms and 2–12% failures. ⚠️ Pending owner: the threshold runs on n2a (the suite at 200 VUs with ≥ 22 members and ≥ 2 owners after the capacity seed; 200 members for credential, 50 members and 5 owners for redemption)

## Layout

```
config/environments.ts   TARGET_ENV → { web, api, readonly }; edge access headers; the local identity switch
fixtures/test.ts         The ONLY place that imports @playwright/test: env, readonly guard, request, memberRequest,
                         adminRequest, adminPage, dataFactory, makeAxeBuilder, consoleErrors
fixtures/auth.ts         Credentials per role, Auth0 Universal Login, the local identity provider (sign-in/up, session renewal, 429 retry)
fixtures/dataFactory.ts  ApiDataFactory: member() (throwaway account: local sign-up or n2a Management API), category(admin),
                         complimentary(admin, member, plan), businessOwner(admin, member?) (BUSINESS access + a business),
                         deviceClient() (an unpaired counter phone: own cookie jar, the web's Origin), counterDevice(owner)
                         (a phone paired through a one-time code, unpaired after the test); pairDevice() retries a 429
fixtures/counter.ts      Counter helpers (specs 17–21): issueCredential (QR link, token + words), redeem, expectRedeemed, publish,
                         untilCounterReady (the business visible with its promotion), businessDate (Buenos Aires),
                         retryPairingAfterRateLimit (a shop phone's browser context resends POST /devices after a 429)
fixtures/localSession.ts Local only: retries the identity provider's sign-in/up/out after a 429 (Retry-After) in browser contexts
fixtures/guards.ts       Read-only guards; fixtures/guards.spec.ts proves them with the read-only mode forced on (project `guards`, local only)
fixtures/edgeAccess.ts   The edge access headers, sent to the environment's own origin only (browser route, API client wrapper,
                         newEnvironmentApiContext); fixtures/edgeAccess.spec.ts proves it and the evidence policy (project `guards`)
setup/auth.setup.ts      Project `setup` (a dependency of ui-* and api): signs in the member and admin accounts once per run →
                         .auth/{env}/{role}.json (storage state) + {role}-token.json (API token), git-ignored; locally also runs the idempotent seed
ui/{flow}.spec.ts        Browser flows (ui-desktop, ui-mobile): landing, plans, legal, home, sign-in, membership, business-profile,
                         promotion-publish (spec 14), discovery (spec 15), admin-members, admin-catalog (16), credential (17),
                         redemption (18: the shop phone pairs, redeems a QR and the words, unpaired red screen),
                         admin-redemptions (19), preferences (20: theme and text size before the first paint, favorites first in the feed, push on/off), redemption-limits (21)
api/{resource}.spec.ts   API checks (api project): health, me, account, plans, subscription, categories, admin-members, business,
                         promotion (14), discovery (15), admin-catalog (16), credential (17), redemption (18), insights (19),
                         redemption-limits (21), preferences (20: preferences and push subscriptions), retention (22)
security/*.spec.ts       Header, unauthenticated-access, direct-origin and served `/config.json` checks (security project, no setup)
data/                    SyntheticDataFactory base (ids prefixed `auto-`, tracked cleanup) and the read-only factory that throws
data/images.ts           solidPng(): generated PNGs for upload tests (promotion photos)
perf/{flow}.js           k6 load scripts with thresholds (health, discovery, credential, redemption, suite: the capacity mix); run against n2a on demand and weekly, never overlapping another n2a run (lean mode, `.github/playbooks/testing.md`)
perf/lib/target.js       BASE_URL (refuses prod), local detection and the edge access headers, shared by the k6 scripts
perf/lib/accounts.js     Member and owner tokens (env, local demo sign-in or local throwaway members) and the 429 retry
perf/lib/flows.js        The member flows (browse, credential, pairing, redeem) shared by the k6 scripts
```

## Environments

Lean mode (no n1) with the subdomain layout (`.agent-os/product/delivery.md`):

```ts
const domain = 'clublibertador.com';
export const environments = {
  local: { web: 'http://localhost:5173', api: 'http://localhost:5173/api', readonly: false },
  n2a: { web: `https://n2a.${domain}`, api: `https://n2a.${domain}/api`, readonly: false },
  prod: { web: `https://${domain}`, api: `https://${domain}/api`, readonly: true },
} as const;
```

`playwright.config.ts` resolves `TARGET_ENV` (failing on unknown values), sets `baseURL` per project, `retries: 2` in CI only, and what a run may record (`evidenceFor`: traces on the first retry and the HTML report only on local; see Writing rules). When an `EDGE_ACCESS_HEADER`/`EDGE_ACCESS_TOKEN` pair is set (n2a), the fixtures add the header to requests for the environment's own origin, and only those (`fixtures/edgeAccess.ts`), to pass Cloudflare Access; an optional second pair `EDGE_ACCESS_HEADER_2`/`EDGE_ACCESS_TOKEN_2` covers Access service tokens that need two headers (`CF-Access-Client-Id` + `CF-Access-Client-Secret`). Secrets come from environment variables only (`.env.local` locally, GitHub Environment secrets in CI).

Sign-in goes through Auth0 Universal Login with the synthetic email + password account of each environment (`AUTOMATION_USER`/`AUTOMATION_PASSWORD`; each environment has its own Auth0 tenant); on n2a the admin account `AUTOMATION_ADMIN_USER`/`_PASSWORD`/`_TOTP_SECRET` (OTP) and the Management API client `AUTOMATION_AUTH0_MGMT_CLIENT_ID`/`_SECRET` on `AUTOMATION_AUTH0_MGMT_DOMAIN` (throwaway members). Locally (DEC-010) the API's own identity provider replaces Auth0: the setup signs in `socio@club.local` and `admin@club.local` with `LOCAL_DEMO_PASSWORD` (`.env.local`), saves their session cookie and renews it with `POST /api/dev-auth/session` (60 per minute per IP) on later runs; sign-in, sign-up and sign-out are limited to 5 per minute per IP, so those calls retry after a 429 honoring `Retry-After` (a full local run waits about a minute or two for it). Locally the fake Mercado Pago completes checkouts (`/api/dev/mercado-pago/preapprovals/{id}/authorize|reject`); elsewhere the paid checkout is a manual sandbox checklist. Counter-device flows pair a synthetic device through the API on local and n2a only.

Fixtures: `memberRequest` and `adminRequest` are API clients (baseURL `{api}/`) with the role's token; `adminPage` is a page with the admin's storage state (never in read-only environments); `dataFactory.member()` creates a signed-in throwaway member and deletes it after the test, `dataFactory.category(adminRequest)` a category; complimentary access from `adminRequest` gives a throwaway member a plan without Mercado Pago; `dataFactory.businessOwner(adminRequest, member?)` adds BUSINESS access and a business named `Comercio Auto …` in a random seed category (readers of seed data filter that prefix out; spreading the categories avoids club-api's write conflicts on one category). A new owner's promotion reaches the feed a few seconds after its access (outbox), so specs poll up to 30 s and long UI flows call `test.slow()`. Throwaway members cost a sign-up (5 per minute per IP locally): reuse one member through a test (`businessOwner(admin, member)`) instead of creating several. Counter flows (specs 18, 19, 21) pair a phone with `dataFactory.counterDevice(owner)` (pairing shares that `sensitive` limit, so it retries after a 429), wait for `untilCounterReady` and let the owner redeem their own credentials (a BUSINESS plan is entitled), which saves a sign-up; a credential costs one of the member's 12 per minute. A shop phone in the browser (`ui/redemption.spec.ts`) is a context without a session (`signedInPage({ cookies: [], origins: [] })`) that pairs on `/mostrador/vincular` with `retryPairingAfterRateLimit`, and opens the credential's `qrUrl` as the camera would; a phone paired through the API moves into a browser with `signedInPage(await device.request.storageState())`. Push subscriptions (spec 20) point at unique endpoints of the allowed push services and are tested on throwaway members (10 per hour per member); where push isn't configured yet (503 `push_unavailable`, VAPID keys pending owner) those tests skip. In the browser (`ui/preferences.spec.ts`) a real push subscription can't complete: headless Chromium denies notifications, the new headless mode has no Push API in Playwright's incognito contexts, and a persistent profile gets `jmt17.google.com` endpoints that the API's push-service allowlist refuses; so the spec stubs only the browser's `Notification` permission and `PushManager` (a unique FCM endpoint with real P-256 keys) while the app, its service worker and the API stay real; real-device push is the owner's manual check. The retention spec (22) seeds `?profile=retention` and runs `POST /admin/retention/run` (local and n2a only, not in the contract); its back-dated records are created once per database, so it asserts the end state (anonymized redemptions in the admin report, nothing left for a second run) rather than the first run's counts. Readers of seed data must also tolerate the capacity profile (spec 23, on n2a and after a local capacity run): 140 `Comercio de prueba NNN` promotions share four titles, so pick targets with a unique title across every feed page.

## Tags

Every test has at least one tag: `test('...', { tag: ['@smoke', '@readonly'] }, ...)`.

| Tag | Meaning |
|---|---|
| `@smoke` | Critical path, fast; runs everywhere (in prod only if also `@readonly`) |
| `@regression` | Full functional coverage; local, n2a |
| `@readonly` | No writes of business data; the only tests allowed in prod |
| `@security` | Header and cookie baseline; always tagged `@smoke @security @readonly`, so it runs in every environment |
| `@backend` | Needs `club-api`; excluded in prod while the backend isn't live (`PROD_BACKEND_ENABLED` unset) |
| `@guard` | Tests of the suite's own guards in `fixtures/*.spec.ts` (read-only mode, edge access, evidence); local only |

Playwright also reads tags from test titles, so never write a tag (for example `@readonly`) inside a title.

### Go-live smoke (spec 23)

No new tag: the go-live smoke is the `@readonly` set run against prod with the backend live, plus the checks automation can't do. In order, after `promote.yml` with `PROD_BACKEND_ENABLED=true`:

1. `TARGET_ENV=prod EXPECTED_VERSION=<promoted sha> PROD_BACKEND_ENABLED=true npx playwright test --project=setup --project=security --project=api --grep '(?=.*@smoke)(?=.*@readonly)'` (14 tests; a plain `--grep @smoke` would select writing tests that the read-only guard fails): health with the promoted SHA, security headers and the direct-origin 403 (`ORIGIN_DIRECT_URL`), the automation account's sign-in and the `@smoke @readonly` API checks
2. `TARGET_ENV=prod EXPECTED_VERSION=<sha> PROD_BACKEND_ENABLED=true npx playwright test`: every `@readonly` test (52 in 26 files today, including `@backend`: plans, me, categories, discovery, preferences, business, insights and admin routes refusing the member), the same set `automation.yml` runs hourly
3. Manual, owner-led (checklist in `delivery.md` › Prod go-live and spec 23 task 4): a real low-value subscription charged and refunded, the owner's test business pairing a real phone and redeeming the owner's credential (QR and words), then the test data removed; push and real-device checks (iOS Safari, Android Chrome)
4. Failure of step 1 or 2 blocks the announcement and triggers the rollback drill (`promote.yml` with the previous version, `rollback: true`), verified with step 1

## Production safety (read-only environments)

Enforced in code, never by convention:

1. **Filter:** when `readonly`, the config defaults to `grep: /@readonly/`, and `automation.yml` always passes `@readonly` for prod (a CLI `--grep` replaces the config filter, so rule 2 catches mistakes)
2. **Auto fixture:** fails any test without `@readonly` before its body runs
3. **Traffic guard:** the browser context (`context.route('**/*')`, with service workers blocked so every request is seen), the `request`/`apiClient` fixtures, `page.request`, `context.request` and `playwright.request.newContext()` abort every non-GET/HEAD request, except the authentication endpoints listed in `READONLY_AUTH_ALLOWLIST` (the Auth0 tenant's login and token URLs)
4. **Data:** `dataFactory` throws when called
5. **Auth:** prod uses a pre-provisioned, least-privilege synthetic account; the login in `auth.setup.ts` (tagged `@readonly`) is the only allowed POST

Never weaken these guards. A test that needs a write isn't a prod test.

## Writing rules

- Import `test` and `expect` only from `fixtures/test.ts` (enforced by a lint rule), so the guards always apply
- **Data:** each test creates its own synthetic data through `dataFactory` and cleans it up; tests are independent and parallel-safe
- **UI:** role-based locators; web-first assertions; no `waitForTimeout`, CSS or XPath selectors, or copy that varies per environment. Run an axe scan (`@axe-core/playwright`, WCAG 2.2 AA) on every new page or state
- **API:** assert the status, the envelope (`content` / `errors[].code`), and the shape from `.github/playbooks/architecture/api-conventions.md`. Every protected endpoint gets `401` (no token) and `403`/`404` (another user's resource) checks
- **Version:** smoke checks that `GET /api/health` returns `{ "status": "UP", "version": "{expected}" }` when `EXPECTED_VERSION` is set
- **Security specs:** every header in `.github/playbooks/security.md` (HSTS except local, `noindex` on n2a), plus `__Host-` prefix, `Secure; HttpOnly; SameSite` on the counter-device cookie
- Never log or attach credentials or tokens. CI artifacts are public and never masked, and a trace or the HTML report holds typed values (`Fill "<password>"` steps), request headers and token responses: `evidenceFor()` (`config/environments.ts`) turns both off outside local, the `setup` project records nothing anywhere, n2a keeps only failure screenshots and prod nothing; `automation.yml` uploads only those screenshots, never `playwright-report/`, traces or `.auth/`. Don't turn tracing on for a deployed environment
- The edge access headers go to the environment's own origin only: never set `extraHTTPHeaders` in the config or pass `edgeAccessHeaders()` to a context. Browser contexts get them from `sendEdgeAccessToOwnOrigin` (the `context`, `signedInPage` and data-factory contexts already do), API clients from `newEnvironmentApiContext` / `withEdgeAccess` (the `request`, `memberRequest`, `adminRequest` and device clients already do); a route handler that calls `route.fetch()` on the own origin passes `edgeAccessOverrides(env, route.request())`. Third-party hosts (Auth0, Cloudinary, push services) get a plain `playwright.request.newContext()`
- Await every Playwright call. Known product bugs get `test.fixme` with an issue link, never a deleted test

## Spec & Task Requirements

- New or changed flows or endpoints get `ui/` or `api/` specs: `@regression`, plus `@smoke` for the critical path, plus `@readonly` only if they write nothing
- New pages or states get an axe scan; new protected endpoints get `401` and `403`/`404` checks
- New variables or secrets are listed by name in `delivery.md` and `.env.example`
- New or changed hot endpoints get a `perf/` k6 script with thresholds (read `BASE_URL` and the edge-access header from the environment; never target prod)
- The expected deliverable names the environments where the specs must pass (local, then n2a after merge)

## Common Issues

| Symptom | Cause | Fix |
|---|---|---|
| `TLS`/certificate errors installing browsers | TLS-inspecting proxy | `$env:NODE_OPTIONS='--use-system-ca'; npx playwright install chromium` (never disable TLS verification) |
| n2a runs get `403` | The runner isn't allowed through the environment's access restriction | Set `EDGE_ACCESS_HEADER` and `EDGE_ACCESS_TOKEN` (and the `_2` pair if Access needs two headers) in the `automation-{env}` environment |
| `Cannot find native binding` (oxlint) or `Unable to resolve @typescript/typescript-win32-x64` (tsc) | A user-level npm config omits optional dependencies | `automation/.npmrc` sets `include=optional`; delete `node_modules/` and reinstall |
| A prod run fails with "write blocked in read-only environment" | A non-`@readonly` test, or a write in a `@readonly` test | Fix the tag or the test; never relax the guard |
| k6 run fails `http_req_failed` with mostly `429` | One member token (300 requests per minute) or one IP (anonymous routes) shared by every VU | Pace the script (think time or `constant-arrival-rate`) and pass one `ACCESS_TOKENS` entry per 10 VUs |
| k6 `setup()` waits about a minute before starting locally | The local sign-in allows 5 per minute per IP, also used by a Playwright run just before | Expected: it honors `Retry-After`; don't run k6 and Playwright at the same time |
| Push tests skipped on n2a | `GET /push/public-key` answers 503 `push_unavailable` until the environment's VAPID keys exist | Expected until the owner sets `VAPID_PUBLIC_KEY`/`VAPID_PRIVATE_KEY` (spec 20) |
| Local run: many `503 dependency_unavailable` (sign-up, cleanup) or pages stuck loading | MongoDB is busy (for example club-api integration tests on the same replica set), so the rate limiter fails closed after 2 s | Don't run the suite while `dotnet test` uses the same MongoDB; rerun |
