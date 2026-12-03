# Technical Spec: Automation Skeleton

## Requirements

- Follow `.github/stacks/automation-playwright/profile.md` › Skeleton and `automation.overview.instructions.md` (environments local, n2a, prod; no n1).
- Projects now: `ui-desktop`, `ui-mobile`, `api`, `security`. The `setup` project and `READONLY_AUTH_ALLOWLIST` (Auth0 tenant URLs) come with spec 07.
- Edge access: when `EDGE_ACCESS_HEADER`/`EDGE_ACCESS_TOKEN` are set, `extraHTTPHeaders` adds them; also support an optional second pair `EDGE_ACCESS_HEADER_2`/`EDGE_ACCESS_TOKEN_2` (Cloudflare Access service tokens use two headers; spec 04 decides).
- Starter specs (all `@smoke @readonly`):
  - `api/health.spec.ts` (`@backend`): `GET /api/health` → 200 `{ status: "UP", version }` (the delivery health contract, not the envelope), `version = EXPECTED_VERSION` when set; `Cache-Control: no-store`.
  - `ui/home.spec.ts`: home renders its main heading, no console errors, axe scan (WCAG 2.2 AA).
  - `security/headers.spec.ts` (`@security`): the header baseline of `.github/playbooks/security.md` on `/` (and on `/api/health`, in a separate `@backend` test): HSTS except local, `X-Robots-Tag: noindex` on n2a only, no `Server` version.
  - `security/unauthenticated.spec.ts` (`@security @backend`): `GET /api/v1/users/me` without a token → 401 with the error envelope (until spec 07 exists, any non-health route proves the fallback policy).
- **`@backend` tag:** every test that needs `club-api` carries it, so prod before go-live (web only, `PROD_BACKEND_ENABLED` unset, spec 06) runs `--grep @readonly --grep-invert @backend`. Later specs tag their API-dependent tests the same way.
- Guard tests (`fixtures/guards.spec.ts`, local only): an untagged test fails under `readonly`; a POST is aborted by the traffic guard; `dataFactory` throws.
- `perf/health.js`: k6, `BASE_URL` and edge headers from env, 20 VUs × 1 min, thresholds `http_req_failed < 1%`, `p(95) < 300 ms`; refuses `BASE_URL` containing the prod domain without `n2a.`.
- Workflows: `.github/workflows/automation-ci.yml` from `ci.yml` (`PATHS` = `automation/**`); `.github/workflows/automation.yml` from `run.yml` (inputs `target-env` ∈ {n2a, prod}, `grep`, `expected-version`; secrets from `automation-n2a`/`automation-prod`), lean mode: no n1 schedules; hourly prod `@readonly`, nightly n2a `@regression`.

## Affected Components

- automation (automation-playwright) at `automation`: created.

## Existing Pattern Reuse

- Searched for `playwright.config.ts`: none. The profile's fixtures are the pattern; `dataFactory` builders are recurring (every feature spec), so `data/` exposes one builder per resource with `auto-` ids and cleanup through the API.

## Delivery

- GitHub Environments `automation-n2a` (`AUTOMATION_USER`, `AUTOMATION_PASSWORD`, `EDGE_ACCESS_*`) and `automation-prod` (`AUTOMATION_USER`, `AUTOMATION_PASSWORD`) are created in spec 06; names are already in `delivery.md`.

## Instruction Impact

### After implementation

- Record the gate duration and test counts in `automation.overview.instructions.md` › Commands; add the `@backend` tag to its Tags table ("needs `club-api`; excluded in prod while the backend isn't live"); note the optional second edge-access header pair if kept.
