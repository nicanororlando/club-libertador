# Playbook: Delivery (Environments, Promotion, Automation)

Read when setting up a project (`project-init`), building the delivery pipeline, adding configuration, secrets, or migrations, or writing automation. The project's filled-in version is `.agent-os/product/delivery.md`.

## Environments

`<app>` is the app slug chosen at init: lowercase letters and digits, for example `nvidia`. The UI and the API share one origin, with the API under `/api`, so no CORS is needed and the frontend needs no API URL per environment.

| Env | Purpose | Web | API | Data | Access | Deployed |
|---|---|---|---|---|---|---|
| **local** | Development | `http://localhost:<port>` | `/api` via the dev-server proxy | Local containers and seed scripts | Developer | By the developer |
| **n2a** | Integration, every merge | `https://<app>n2a.com` | `https://<app>n2a.com/api` | Synthetic, resettable | Team only (SSO or IP allowlist), `noindex` | Automatically on `main` |
| **n1** | Pre-production / UAT | `https://<app>n1.com` | `https://<app>n1.com/api` | Production-like, anonymized | Team and testers, `noindex` | After approval |
| **prod** | Production | `https://<app>.com` | `https://<app>.com/api` | Real | Public | After approval |

### Environment modes

| Mode | Environments | Use when |
|---|---|---|
| **standard** (default) | local, n2a, n1, prod | A team with testers or customers who need a production-like UAT environment, or anonymized production data for testing |
| **lean** | local, n2a, prod | A solo developer or a small team, a tight budget, or no production data yet |

The mode is chosen at `project-init`, recorded in `agent-os.yml` (`environments`) and in the delivery ADR. In **lean** mode, read every n1 reference in playbooks, profiles, and templates this way: performance tests (k6) and full AI evals run on n2a, on demand or on a schedule that doesn't overlap other n2a runs; UAT happens on n2a; `promote.yml` promotes straight to prod (delete its n1 jobs); there is no anonymized-data environment; the `n1` and `automation-n1` GitHub environments and the `envs/n1` infrastructure root don't exist.

### Domain layout

- **Separate domains** (default): `<app>n2a.com`, `<app>n1.com`, `<app>.com`
- **Subdomains of the prod domain:** `n2a.<app>.com` (and `n1.<app>.com`); one domain to buy. Lower environments are then **same-site** with prod, so: host-only `__Host-` cookies, an exact `Origin` allowlist per environment (prod never trusts a lower environment), separate identity tenants, secrets, and data stores per environment, lower environments always behind the edge restriction, and never real data outside prod

- **Same origin:** the host or CDN routes `/api/*` to the API (or BFF) and everything else to the web app. With several backends, the primary one owns `/api` (and `/api/health`); each other backend gets a prefix `/api/{name}/` (health at `/api/{name}/health`), routed longest-prefix-first at the edge and in the dev proxy. Locally, the dev server proxies `/api` (for example Vite `server.proxy`)
- **Build once:** one versioned artifact per component (tagged with the git SHA) is promoted unchanged. Environment-specific values come from the environment at deploy or run time, never from a rebuild. The web app reads public runtime settings from `/config.json` when it needs any
- **Non-production protection:** n2a and n1 send `X-Robots-Tag: noindex` and are restricted at the edge: SSO or an IP allowlist for people, plus a secret request header (`EDGE_ACCESS_HEADER: EDGE_ACCESS_TOKEN`) for automation and ZAP. Production data never reaches a lower environment unless it's anonymized
- **Polyrepo:** only the repository that owns `automation` holds `automation.yml`; the others trigger it remotely after each deploy (see the comment at the top of the workflow templates)
- **Static sites without a backend** publish `/version.json` (`{ "version": "<commit sha>" }`) instead; automation checks it (the one behind the edge's `/api` is reachable from outside; internal services only internally) answers `GET /api/health` anonymously with `{ "status": "UP", "version": "<commit sha>" }` and nothing else. Internal probes (actuator, `/health`) may stay on internal paths. Automation checks that the deployed version is the expected one

## Configuration & secrets

- GitHub Environments `n2a`, `n1`, and `prod` hold per-environment **variables** (non-secret) and **secrets**. `n1` and `prod` require reviewers; `prod` deploys only from `main`
- Prefer OIDC federation to the cloud provider (`id-token: write`) over long-lived deploy keys
- Automation secrets live in `automation-n2a`, `automation-n1`, and `automation-prod` (no reviewers, `main` only), so scheduled runs aren't blocked by deploy approvals (AI components add `ai-evals` for eval-run provider keys, same rules): `AUTOMATION_USER` and `AUTOMATION_PASSWORD` (synthetic, least-privilege accounts), and for n2a/n1 `EDGE_ACCESS_HEADER` and `EDGE_ACCESS_TOKEN`
- Local: `.env.local` files are git-ignored; each component documents its variables in `.env.example` (names only, never values)
- `delivery.md` lists every variable and secret **by name** per environment. Values never appear in the repository

## Pipeline

Created from `.github/templates/workflows/` by the Phase 0 "Delivery pipeline" roadmap item:

```
deploy.yml  (push main)   security gates + build (gate per component, image scan, SBOM + provenance, publish artifacts tagged <sha>)
                          → infra apply n2a → verify provenance, deploy n2a → automation @smoke|@regression (+ @security) + ZAP baseline
promote.yml (manual)      version=<sha> verified on n2a → [approval] infra + deploy n1 → automation → k6 performance
                          → target=prod: [approval] deploy prod → automation @readonly
```

- **Build once:** artifacts are published to durable storage (registry, package feed, or release asset) under the commit SHA. Deploys fetch that version and never rebuild. Workflow-run artifacts are not used for promotion
- **Separate workflows:** a pending prod approval never blocks n2a. `deploy.yml` and `promote.yml` each run one at a time, holding the lock across deploy and verification
- **Gates:** n2a deploys only after the security workflow passes for that SHA; promotion requires a successful `deploy.yml` run for the version; a failed stage stops promotion
- **Infrastructure** (`hosting.md`) is applied by the pipeline before the app, with the same approvals
- **Observability** (`observability.md`): every deploy is a marker on dashboards; SLO burn-rate alerts and the hourly prod smoke page the owner listed below
- **Migrations** run before the app deploys and are backward compatible (expand, migrate, contract), so the previous version keeps working during rollout and rollback
- **Rollback:** run `promote.yml` with a previously promoted `version`, `rollback: true`, and the target environment. Only that environment is redeployed (prod still needs approval) and verified with `@smoke`. n2a is rolled forward with a revert commit
- **Repository settings** (once, during the delivery pipeline spec): protect `main` (merges via PR only, required checks: every `<component> gate` (a gate skipped because its component didn't change counts as passing) and the `security / ...` jobs, no force pushes); create the environments `n2a`, `n1` (reviewers), `prod` (reviewers, `main` only), and `automation-n2a|n1|prod` (no reviewers, `main` only)

## Automation per environment

The `automation` component (profile `automation-playwright`) runs one Playwright suite against any environment, selected by `TARGET_ENV`:

| Env | When | UI | API | Tags run | Creates data |
|---|---|---|---|---|---|
| local | By developers, before committing flow changes (web in real-API mode) | ✔ | ✔ | All | Yes (local) |
| n2a | After every deploy | ✔ | ✔ | `@smoke`, `@regression` | Yes: synthetic data, cleaned up |
| n1 | After promotion and nightly | ✔ | ✔ | `@smoke`, `@regression` | Yes: synthetic data, cleaned up |
| prod | After promotion and hourly | ✔ | ✔ | `@readonly` only | **Never** |

- `@smoke`: fast critical-path checks (health, version, main pages, login)
- `@regression`: full functional coverage of flows and endpoints
- `@readonly`: safe in production (GET only, synthetic account, no writes). Production safety is enforced in code (filter, fixture, and traffic guard); see the automation profile
- `@security`: header and cookie checks, always also tagged `@smoke @readonly`, so they run in every environment
- Component-level tests (unit, integration, mocked e2e) stay in each component and run in its pre-merge gate

## Output: `.agent-os/product/delivery.md`

```markdown
# Delivery

> App slug: [app] · Pipelines: .github/workflows/deploy.yml (n2a), promote.yml (n1, prod) · Decided: DEC-[NNN]

| Env | Web | API | Hosting target | Access | Promotion |
|---|---|---|---|---|---|
| local | http://localhost:[port] | /api (dev proxy) | Developer machine | Developer | — |
| n2a | https://[app]n2a.com | https://[app]n2a.com/api | [hosting or "undecided"] | [restriction], noindex | Automatic on main |
| n1 | https://[app]n1.com | https://[app]n1.com/api | [...] | [restriction], noindex | Approval by [reviewers] |
| prod | https://[app].com | https://[app].com/api | [...] | Public | Approval by [reviewers] |

## Variables & secrets (names only)

| Name | Kind | Used by | local | n2a | n1 | prod |
|---|---|---|---|---|---|---|

## Automation

[Accounts per environment (names only), schedules, owners of failures]

## Observability & performance

[Backend, dashboards, SLOs (defaults: 99.9% availability, p95 < 500 ms), alert routing and on-call owner, k6 thresholds per hot endpoint]

## Prod go-live (only with a lean start; `hosting.md`)

[Trigger (the first real data); the checklist: identity tenant, apply the prod stack, set `PROD_BACKEND_ENABLED`, runtime flags, bootstrap admin, read-only automation, rollback and restore check, legal notices]

## Progressive scaling

| Resource | Start | Trigger | Next step |
|---|---|---|---|

## Rollback

[Procedure; who may approve]
```
