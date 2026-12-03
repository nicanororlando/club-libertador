# Stack Profile: `automation-playwright`

| Field | Value |
|---|---|
| Id | `automation-playwright` |
| Version | 1.0.0 |
| Kind | automation |
| Summary | One Playwright + TypeScript suite that tests the UI (browser) and the API (`request` fixture) of any environment, chosen by `TARGET_ENV` (local, n2a, n1, prod) |
| Fits | Every project with a UI or an HTTP API; activated by default as component `automation` at `automation/` |
| Why | One free tool for UI and API, whatever the backend stack: one runner, one CI job, one place for test secrets, and production-safe through `@readonly` |
| Detect (existing code) | `playwright.config.ts` that reads `TARGET_ENV` |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name | `automation` |
| `<component-path>` | Folder | `automation` |
| `<app>` | App slug used in domains | `nvidia` |
| `<local-web-port>` | Port of the local web app (its dev proxy serves `/api`); for an API-only system, the local API port | `5173` |

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Environments, layout, tags, fixtures, writing rules, spec requirements |
| `definition-of-done.instructions.md` | `<component-path>/**` | Gate and checklist |

**Workflows:** `ci.yml` → `.github/workflows/<component>-ci.yml` (gate), and `run.yml` → `.github/workflows/automation.yml` (reusable runner called by `deploy.yml` and `promote.yml`, plus schedules).

## Validation gate

```bash
npm run lint && npm run typecheck && npm run format:check && npx playwright test --list
```

## Skeleton (first spec for this component)

1. `npm init playwright@latest <component-path>` (TypeScript), then add the dependencies with `npm install --save -D`: `@axe-core/playwright`, `dotenv`, oxlint, prettier
2. Add `config/environments.ts`, `playwright.config.ts` (projects chosen from what the system has: `setup` only with authentication, `ui-desktop` + `ui-mobile` only with a UI, `api` only with an HTTP API, and always `security`), `fixtures/test.ts` (the read-only guards from the overview, `dataFactory`), a lint rule that forbids importing `@playwright/test` outside `fixtures/`, and `.env.example`; git-ignore `.env*.local`, `.auth/`, `playwright-report/`, and `test-results/`
3. Add the scripts `test`, `test:ui`, `report`, `lint`, `typecheck`, `format`, `format:check`
4. Add starter specs for what exists: `api/health.spec.ts` (`@smoke @readonly`: status and version) if there's an API, `ui/home.spec.ts` (`@smoke @readonly`, axe scan) if there's a UI, and always `security/headers.spec.ts` (`@smoke @security @readonly`, the header baseline from `.github/playbooks/security.md`)
5. Copy `ci.yml` and `run.yml` (see Files), fill in the placeholders, and create the `automation-{env}` GitHub Environments and secrets listed in `.agent-os/product/delivery.md`
6. Add `perf/health.js` (k6, `BASE_URL` + edge-access header from env, thresholds per `.github/playbooks/testing.md`)
7. Run the gate, then `TARGET_ENV=local npx playwright test` against the running stack; record the results in the overview's **Commands** section

## Common issues

| Symptom | Cause | Fix |
|---|---|---|
| `TLS`/certificate errors installing browsers | TLS-inspecting proxy | `$env:NODE_OPTIONS='--use-system-ca'; npx playwright install chromium` (never disable TLS verification) |
| n2a/n1 runs get `403` | The runner isn't allowed through the environment's access restriction | Set `EDGE_ACCESS_HEADER` and `EDGE_ACCESS_TOKEN` in the `automation-{env}` environment |
| A prod run fails with "write blocked in read-only environment" | A non-`@readonly` test, or a write in a `@readonly` test | Fix the tag or the test; never relax the guard |
