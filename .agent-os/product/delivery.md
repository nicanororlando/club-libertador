# Delivery

> App slug: clublibertador · Mode: lean (local, n2a, prod) · Domain layout: subdomains of `clublibertador.com` · Pipelines: .github/workflows/deploy.yml (n2a), promote.yml (prod) · Decided: DEC-004

| Env | Web | API | Hosting target | Access | Promotion |
|---|---|---|---|---|---|
| local | http://localhost:5173 | /api (Vite dev proxy → http://localhost:5080) | Developer machine (MongoDB in Docker) | Developer | — |
| n2a | https://n2a.clublibertador.com | https://n2a.clublibertador.com/api | Cloudflare Pages + Worker (`/api/*`) → Azure Container Apps (Brazil South, scale to zero); Atlas M0 (São Paulo) | Cloudflare Access (email one-time PIN, team only) + edge access header for automation and ZAP, `noindex` | Automatic on `main` |
| prod | https://clublibertador.com | https://clublibertador.com/api | Cloudflare Pages + Worker (`/api/*`) → Azure Container Apps (Brazil South, 1 replica minimum); Atlas FLEX from go-live (São Paulo) | Public | Approval by @nicanororlando |

- **Subdomain layout:** n2a is same-site with prod, so: host-only `__Host-` cookies (counter-device credential), an exact `Origin` allowlist per environment (prod never trusts n2a), a separate Auth0 tenant, Mercado Pago credentials (n2a uses test credentials), Cloudinary folder, Atlas project and secrets per environment, n2a always behind Cloudflare Access, and never real data outside prod.
- **Edge-only origin:** the Container App accepts `/api` traffic only with the origin secret header added by the Cloudflare Worker (constant-time comparison, current and previous values accepted, rotated every 90 days).
- **Build once:** `web` is published as a versioned static bundle and `club-api` as a GHCR image, both tagged with the commit SHA and promoted unchanged; the web app reads environment settings (Auth0 domain, client id, audience) from `/config.json`.
- **Health:** `GET /api/health` → `{ "status": "UP", "version": "<commit sha>" }`, anonymous.

## Variables & secrets (names only)

| Name | Kind | Used by | local | n2a | prod |
|---|---|---|---|---|---|
| `APP_PUBLIC_URL` | variable | club-api | ✔ | ✔ | ✔ |
| `AUTH0_DOMAIN` | variable | club-api, web (`/config.json`) | ✔ | ✔ | ✔ |
| `AUTH0_AUDIENCE` | variable | club-api, web (`/config.json`) | ✔ | ✔ | ✔ |
| `AUTH0_SPA_CLIENT_ID` | variable | web (`/config.json`) | ✔ | ✔ | ✔ |
| `MONGODB_URI` | secret | club-api | ✔ (local container) | ✔ | ✔ |
| `MERCADOPAGO_ACCESS_TOKEN` | secret | club-api (billing) | ✔ (test) | ✔ (test) | ✔ |
| `MERCADOPAGO_WEBHOOK_SECRET` | secret | club-api (billing) | ✔ (test) | ✔ (test) | ✔ |
| `CLOUDINARY_URL` | secret | club-api (catalog) | optional (local storage) | ✔ | ✔ |
| `CREDENTIAL_SIGNING_KEY` / `CREDENTIAL_SIGNING_KEY_PREVIOUS` | secret | club-api (redemption: QR tokens) | ✔ | ✔ | ✔ |
| `AUTH0_MGMT_CLIENT_ID`, `AUTH0_MGMT_CLIENT_SECRET` | secret | club-api (Auth0 Management: verification email, admin flag, deletion) | ✔ (n2a tenant) | ✔ | ✔ |
| `AUTH0_MGMT_DOMAIN` | variable | club-api (the tenant's canonical domain for the Management API; `AUTH0_DOMAIN` stays the token issuer, which may be a custom domain) | ✔ (n2a tenant) | ✔ | ✔ |
| `VAPID_PUBLIC_KEY` / `VAPID_PRIVATE_KEY` / `VAPID_SUBJECT` | variable / secret / variable | club-api (notifications) | ✔ | ✔ | ✔ |
| `Plans__{i}__PriceArs` | variable (optional) | club-api (overrides DEC-001 prices; restart to apply) | — | optional | optional |
| `ASPNETCORE_ENVIRONMENT` | variable | club-api | `Development` | `N2a` | `Production` |
| `GHCR_PULL_TOKEN` | secret (Key Vault `ghcr-pull-token`, only while the GHCR packages are private) | Container Apps registry pull (yearly rotation) | — | ✔ | ✔ |
| `GRAFANA_CLOUD_TOKEN` / `GRAFANA_ANNOTATION_TOKEN` | secret (environments `n2a`, `prod`) | infra (observability) / deploy and promote markers | — | ✔ | ✔ |
| `GRAFANA_URL` | repository variable | deploy and promote markers (`infra/scripts/annotate-deploy.sh`); Terraform reads `grafana_url` from the tfvars | — | ✔ | ✔ |
| `AUTH0_GOOGLE_CLIENT_SECRET` | secret (write-only in Terraform) | infra (Google connection; the client id is `google_client_id` in the tfvars) | — | optional | optional |
| `DEPLOYMENT_ENVIRONMENT` | variable (set by Terraform) | club-api (`deployment.environment` on every signal) | `local` | `n2a` | `prod` |
| `ATLAS_ORG_ID` | variable | infra | — | ✔ | ✔ |
| `ORIGIN_SHARED_SECRET` / `ORIGIN_SHARED_SECRET_PREVIOUS` | secret | club-api, Cloudflare Worker | — | ✔ | ✔ |
| `BOOTSTRAP_ADMIN_EMAIL` | variable (optional, removed after first use) | club-api | ✔ | ✔ | go-live only |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | variable | club-api, web error reporter | — | ✔ | ✔ |
| `OTEL_EXPORTER_OTLP_HEADERS` | secret | club-api | — | ✔ | ✔ |
| `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` | variable (OIDC) | deploy.yml, promote.yml, infra | — | ✔ | ✔ |
| `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID` | secret (environments `n2a`, `prod`; one token each) / repository variable | infra, web deploy | — | ✔ | ✔ |
| `MONGODB_ATLAS_PUBLIC_KEY`, `MONGODB_ATLAS_PRIVATE_KEY` | secret (environments `n2a`, `prod`; one key each) | infra | — | ✔ | ✔ |
| `TF_API_TOKEN` | secret (environments `n2a`, `prod`; one token each) | infra (HCP Terraform) | — | ✔ | ✔ |
| `AUTH0_TF_CLIENT_ID`, `AUTH0_TF_CLIENT_SECRET` | secret (environments `n2a`, `prod`) | infra (Auth0 Management API, per tenant) | — | ✔ | ✔ |
| `AUTH0_EMAIL_PROVIDER_API_KEY` | secret | infra (Auth0 custom email provider) | — | optional | ✔ |
| `ALLOWED_LICENSES` | repository variable | security.yml | — | — | — |
| `CODEQL_ENABLED`, `GHAS_ENABLED` | repository variable (set by `infra/bootstrap` from `codeql_enabled` / `ghas_enabled`, which also choose the required checks on `main`) | security.yml (CodeQL or semgrep; dependency review) | — | — | — |
| `PROD_BACKEND_ENABLED` | repository variable | promote.yml, infra-ci.yml, automation.yml | — | — | ✔ (at go-live, stage 1) |
| `PROD_LAUNCH_MODE` | repository variable (`LIVE` opens the web; anything else keeps `PRELAUNCH`; needs `PROD_BACKEND_ENABLED`) | promote.yml (web `launchMode`), automation.yml (`@backend` in prod) | — | — | ✔ (at go-live, stage 2) |

Values live only in GitHub Environments (`n2a`, `prod`), the platforms' secret stores, and git-ignored `.env.local` files; each component lists its variables in `.env.example`.

- **club-api at runtime (n2a, prod):** plain settings (`ASPNETCORE_ENVIRONMENT`, `DEPLOYMENT_ENVIRONMENT`, `APP_PUBLIC_URL`, `AUTH0_*`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `VAPID_PUBLIC_KEY`, `VAPID_SUBJECT`, `BOOTSTRAP_ADMIN_EMAIL`) come from Terraform outputs and `infra/envs/<env>/<env>.auto.tfvars`; secrets are Key Vault references (DEC-011): Terraform writes `MONGODB_URI`, `AUTH0_MGMT_CLIENT_SECRET`, `ORIGIN_SHARED_SECRET(_PREVIOUS)` and `CREDENTIAL_SIGNING_KEY(_PREVIOUS)` (both rotated every calendar quarter); the owner sets `MERCADOPAGO_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET`, `CLOUDINARY_URL`, `VAPID_PRIVATE_KEY`, `OTEL_EXPORTER_OTLP_HEADERS` and `GHCR_PULL_TOKEN` once with `az keyvault secret set` (`docs/runbooks/go-live-owner-checklist.md`) over placeholders that pass club-api's startup validation (the integrations answer 503 until then). None of these are GitHub secrets. Guards in Terraform: `external_secret_env` accepts only those owner-set names; the runtime module rejects the local substitutes of DEC-010 (`DevAuth:*`, `MercadoPago:Mode=Fake`, `Media:Mode=Local`, `Seed:OnStartup`, `ASPNETCORE_ENVIRONMENT=Development`); `vapid_public_key` needs `vapid_private_key_in_key_vault = true` (the private key is set first, because club-api refuses to start with a public key and no matching private key).
- **web `/config.json`:** written at deploy time from the Terraform output `web_config` (`auth0Domain`, `auth0ClientId`, `auth0Audience`, `environment`) plus `launchMode` (`LIVE` on n2a; prod `PRELAUNCH` until `PROD_BACKEND_ENABLED`), so `AUTH0_DOMAIN`, `AUTH0_AUDIENCE` and `AUTH0_SPA_CLIENT_ID` are not entered by hand.
- **Pipeline credentials by scope:** no infrastructure credential is a repository secret (every workflow on every branch can read those, outside the `prod` reviewer and `main`-only rule; `infra/bootstrap/verify.ps1` checks it). Environments `n2a` and `prod` each hold their own `TF_API_TOKEN`, `CLOUDFLARE_API_TOKEN`, `MONGODB_ATLAS_PUBLIC_KEY`, `MONGODB_ATLAS_PRIVATE_KEY`, `GRAFANA_CLOUD_TOKEN`, `AUTH0_TF_CLIENT_ID`, `AUTH0_TF_CLIENT_SECRET`, `GRAFANA_ANNOTATION_TOKEN` (optional `AUTH0_GOOGLE_CLIENT_SECRET`, `AUTH0_EMAIL_PROVIDER_API_KEY`) and the variable `AZURE_CLIENT_ID`; repository variables `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `CLOUDFLARE_ACCOUNT_ID`, `ATLAS_ORG_ID`, `GRAFANA_URL`, `CODEQL_ENABLED`, `GHAS_ENABLED`. Every Terraform run happens inside the environment of its root: n2a plans on pull requests and applies in `n2a`, prod plans (from `main`) and applies in `prod`; there is no plan identity outside an environment. ⚠️ Pending owner: `n2a` accepts any branch, and on the current plans its HCP Terraform token (free plan, one owners team) and its Cloudflare token (account-wide Pages and Workers permissions, shared zone) can still reach prod; options in `docs/runbooks/go-live-owner-checklist.md` §2.

## Bootstrap

Applied once by the owner with their own credentials (`infra/bootstrap`, state in the hand-made HCP Terraform workspace `bootstrap`), verified with `pwsh infra/bootstrap/verify.ps1`; step by step in `docs/runbooks/go-live-owner-checklist.md` §3. ⚠️ Pending owner: apply, then record the outputs here.

| Creates | Names |
|---|---|
| HCP Terraform (state and locking only, local execution) | organization `clublibertador`, project `club-libertador`, workspaces `n2a`, `prod` |
| Azure (Brazil South) | `rg-clublibertador-n2a`, `rg-clublibertador-prod`; identities `id-club-api-<env>` (Key Vault Secrets User on its group); provider registrations (`Microsoft.App`, `Microsoft.KeyVault`, `Microsoft.ManagedIdentity`, `Microsoft.OperationalInsights`, `Microsoft.Consumption`) |
| GitHub OIDC identities (Entra apps, no secrets) | `github-clublibertador-n2a` / `-prod` (subject `environment:<env>`; Contributor + Key Vault Secrets Officer on their group). No identity for pull requests or jobs without an environment |
| Cloudflare zone settings (`infra/modules/zone`) | SSL strict, HTTPS only, TLS ≥ 1.2, HSTS one year, `X-Robots-Tag: noindex, nofollow` on `n2a.clublibertador.com`, Free Managed WAF ruleset |
| GitHub repository settings | environments `n2a` (any branch, for `infra-apply.yml`), `prod` (reviewer @nicanororlando, `main` only), `automation-n2a`, `automation-prod` (`main` only); `main` protection (PR, required checks: the component gates, the scanners, and the SAST and dependency-review jobs that run, CodeQL and dependency review by default; no force pushes, signed commits); the repository and environment variables above |

Outputs to record (no secrets): tenant id, subscription id, apply client ids per environment, zone id.

## Infrastructure

| Env | Edge (Cloudflare) | Runtime (Azure, `rg-clublibertador-<env>`) | Data (Atlas) | Identity (Auth0) |
|---|---|---|---|---|
| n2a | Pages `clublibertador-n2a`, Worker `api-proxy-n2a` on `n2a.clublibertador.com/api/*`, Access app `clublibertador-n2a` (email PIN for the owner; service token `automation-n2a` read from the single header `X-Edge-Access-Token`; Mercado Pago webhook path bypassed) | `club-api-n2a` (0–3 replicas, 0.5 vCPU / 1 GiB) in `cae-clublibertador-n2a`, `log-clublibertador-n2a` (30 days, 0.5 GB/day cap), `kv-clublib-n2a-<suffix>`, budget USD 10 | project `clublibertador-n2a`, M0 `club-n2a`, user `club-api` | tenant `clublibertador-n2a`, custom domain `auth.n2a.clublibertador.com` |
| prod | Pages `clublibertador-prod`, Worker `api-proxy-prod` (404 on `/api/*` until go-live), no Access | budget USD 30 now; at go-live `club-api-prod` (1–3 replicas), `kv-clublib-prod-<suffix>` (purge protection) | at go-live: project `clublibertador-prod` (termination protection), FLEX `club-prod` (daily snapshots, last 8) | at go-live: tenant `clublibertador`, `auth.clublibertador.com` |

- `backend_enabled` (prod: `-var backend_enabled=<PROD_BACKEND_ENABLED>` from the pipeline) gates runtime, data, secrets, Auth0 and observability with `count`; `infra/envs/prod/tests` proves the lean start plans only the edge and the budget.
- Outputs the pipeline consumes (no secrets): `web_config`, `container_app_name`, `resource_group_name`, `pages_project_name`; for the owner: `key_vault_name`, `origin_direct_url` (`ORIGIN_DIRECT_URL`), `edge_access_header`, `atlas_backup` (backup mode of the Atlas tier); sensitive (copied once to `automation-n2a`): `edge_access_token`, `automation_passwords`, `automation_management_client_secret`.

## Pipeline

| Workflow | Trigger | Does |
|---|---|---|
| `infra-ci.yml` | push (not `main`), PR, manual | `infra gate` (fmt, tflint with `infra/.tflint.hcl`, trivy, validate, `terraform test` with mocked providers, script tests); on PRs `infra plan (n2a)` (environment `n2a`) in the job summary; run manually from `main`, `infra plan (prod)` inside the `prod` environment (approval), to review a prod plan before promoting |
| `infra-apply.yml` | manual, any branch | n2a apply before merge (for example a new Auth0 setting) |
| `deploy.yml` | push to `main` | `security` + `gate and build (web)` / `gate and build (club-api)` (gates, Trivy image scan; read-only token) → `publish (web)` (`ghcr.io/nicanororlando/club-libertador-web:<sha>` OCI artifact) / `publish (club-api)` (`ghcr.io/nicanororlando/club-api:<sha>`), each with SBOM and provenance attestations and no project code → `terraform apply` n2a → `deploy-n2a` (verify attestations signed by `deploy.yml` on `main`, `az containerapp update` by digest, `wrangler pages deploy` (exact version, no install scripts) with a checked `/config.json`, Grafana marker; secrets per step) → `verify-n2a` (`@smoke|@regression`) and `dast-n2a` (ZAP baseline, image pinned by digest) |
| `promote.yml` | manual (`version`, `rollback`) | `check` (SHA is on `main` and has a successful `deploy.yml` push run there, or for rollback a successful earlier run titled `promote <sha>`; resolves digests) → `deploy-prod` (one approval: verify attestations signed by `deploy.yml` on `main`, prod `terraform apply` unless rollback, club-api only with `PROD_BACKEND_ENABLED`, web `LIVE` only with `PROD_BACKEND_ENABLED` and `PROD_LAUNCH_MODE=LIVE` (else `PRELAUNCH`, and `/api/health` is checked for the promoted SHA when the backend is on), marker) → `verify-prod` (`@readonly`) |
| `terraform.yml` | called | shared plan/apply for one root, with `infra/scripts/plan-guard.sh` blocking any data-store delete or replace unless explicitly allowed |

Durations: ⚠️ Pending owner: measured on the first runs (infra gate locally: about 1 minute once providers are cached).

## Automation

- Accounts (synthetic, least privilege, one per environment): `AUTOMATION_USER` / `AUTOMATION_PASSWORD` (an Auth0 email + password member with complimentary access) in `automation-n2a` and `automation-prod`; `EDGE_ACCESS_HEADER` / `EDGE_ACCESS_TOKEN` and `ORIGIN_DIRECT_URL` in `automation-n2a` (`ORIGIN_DIRECT_URL` also in `automation-prod` at go-live; Terraform output `origin_direct_url`, used by `security/origin.spec.ts`, which expects 403 `origin_forbidden`). The Access application reads the service token from one header (`read_service_tokens_from_header`): `EDGE_ACCESS_HEADER` = `X-Edge-Access-Token`, `EDGE_ACCESS_TOKEN` = the JSON `{"cf-access-client-id": …, "cf-access-client-secret": …}` (Terraform output `edge_access_token`), so the second pair (`EDGE_ACCESS_HEADER_2` / `_TOKEN_2`, `CF_ACCESS_CLIENT_ID` / `_SECRET`) isn't needed. The accounts are Terraform `automation_users` with generated passwords: `docs/runbooks/automation-accounts.md`.
- n2a only: `AUTOMATION_AUTH0_MGMT_CLIENT_ID` / `_SECRET` (throwaway test users, `dataFactory.member()`) with `AUTOMATION_AUTH0_MGMT_DOMAIN` (variable: the tenant's canonical domain, the Management API audience, not the custom login domain), and the admin account `AUTOMATION_ADMIN_USER` / `_PASSWORD` / `_TOTP_SECRET`. Prod automation never uses an admin account.
- Local only (`automation/.env.local`, never in CI): `LOCAL_DEMO_PASSWORD`, the password of the local demo accounts (club-api `DevAuth:DemoPassword`, DEC-010); the setup project signs in `admin@club.local` and `socio@club.local` with it.
- k6 (`automation/perf/`, on demand from the owner's machine against n2a; passed with `-e`, never stored in files): `BASE_URL` (the scripts refuse prod), the `EDGE_ACCESS_*` pair above, `ACCESS_TOKENS` (secret: access tokens of entitled synthetic n2a members, comma-separated; discovery needs one per 10 VUs, credential and redemption one per VU, as credentials are limited to 12 per minute per member), `OWNER_TOKENS` (secret, redemption only: access tokens of synthetic business owners whose businesses have a visible promotion without a redemption limit; each owner pairs up to 10 phones per hour and a business holds 20, so at least `DEVICES`/10 owners), and the tuning variables `VUS`, `DURATION`, `THINK_TIME` (discovery), `REFRESH_SECONDS` (credential), `DEVICES` and `ITERATION_SECONDS` (redemption), `RATE` (health). The capacity suite (`perf/suite.js`, spec 23) takes the same `ACCESS_TOKENS` (at least 22 for 200 VUs) and `OWNER_TOKENS`, plus `SEED_PROFILE` (`capacity`: runs the admin seed first) with `ADMIN_TOKEN` (secret: an access token of the n2a admin account, only for that seed). Locally the scripts sign in the demo accounts with `LOCAL_DEMO_PASSWORD` (`LOCAL_ACCOUNTS` members, `LOCAL_OWNERS` owners); the suite adds throwaway members as needed, granted complimentary access by `LOCAL_ADMIN` (default `admin@club.local`). ⚠️ Pending owner: provision the synthetic n2a members and owners for `ACCESS_TOKENS` / `OWNER_TOKENS` (200 members for the credential threshold run).
- Auth0: the n2a tenant also serves local development (its own `web-local` application, synthetic users only); prod has its own tenant.
- Tests that need `club-api` are tagged `@backend`; before go-live prod runs `@readonly` without them.
- Evidence (the repository is public, so are its artifacts): runs against n2a and prod write no trace and no HTML report (they hold typed passwords, request headers and token responses) and the sign-in project records nothing anywhere; the masked job log is the record. n2a uploads only the screenshots of failed tests (3 days); prod uploads nothing. The edge access header goes to the environment's own origin only.
- n2a: `@smoke` + `@regression` (+ `@security`) after every deploy, ZAP baseline after each deploy, k6 performance on demand and weekly (lean mode: performance runs on n2a, never overlapping another n2a run).
- prod: `@readonly` after every promotion and hourly.
- Failures are owned by @nicanororlando (alerts to nicanororlando@gmail.com).

## Observability & performance

- **Backend:** OpenTelemetry (traces, metrics, logs) → Grafana Cloud free tier; `service.name`, `service.version` (commit SHA) and `deployment.environment` on every signal; deploy markers on the dashboards.
- **SLOs:** 99.9% availability and p95 < 500 ms for `/api` in prod; redemption verify p95 < 300 ms (a member is waiting at the counter).
- **Alerts:** SLO burn rate, failed hourly prod smoke, redemption and credential failures, Mercado Pago webhook, signature and API failures, web push failures, retention job failures, stuck account deletions, outbox backlog and spikes of 401/403/429 or forged credentials, by email to nicanororlando@gmail.com.
- **As code (`infra/modules/observability`, per environment):** folder `club-libertador <env>`, dashboard `club-api (<env>)` with deploy markers (tags `deploy`, `<env>`), receiver `owner-email-<env>`, rules `slo-burn-rate-fast` (14.4× over 1 h and 5 m), `slo-burn-rate-slow` (6× over 6 h and 30 m), `api-latency-p95`, `redemption-verify-latency` (`POST /api/v1/redemptions` p95 > 300 ms), `redemption-errors`, `credential-issuance-errors` (5xx > 1% and ≥ 3 in 10 m), `redemption-invalid-credentials-spike`, `push-send-failures`, `mercadopago-webhook-failures`, `billing-webhook-signature-failures`, `mercadopago-api-errors`, `auth-denials-spike`, `retention-job-failures`, `account-deletion-failures` and `outbox-backlog` (the last three also read club-api's logs in Loki), each linking `docs/runbooks/<rule>.md`; the hourly prod smoke alerts through GitHub Actions failure emails (`docs/runbooks/prod-smoke-failed.md`). n2a rules are created paused (low traffic); prod rules exist from go-live. club-api has no outbox backlog gauge yet, so `outbox-backlog` uses give-ups and retries as proxies.
- **k6 thresholds:** feed and promotion detail p95 < 500 ms; credential refresh and redemption verify p95 < 300 ms; error rate < 1% at 200 virtual users.
- **Web vitals (field, reported by `web`):** LCP < 2.5 s on a mid-range phone over 4G, INP < 200 ms, CLS < 0.1; WCAG 2.2 AA; last two versions of Chrome, Edge, Firefox and Safari, iOS Safari 17+ and Android Chrome.

## Prod go-live (lean start)

Until the first real members exist, prod runs only its public parts: the prod stack is written and tested with mocked providers on PRs (its real plan runs from `main`, inside the `prod` environment) but its backend is not applied, and `promote.yml` skips backend jobs while `PROD_BACKEND_ENABLED` is not `true`. Go-live flips two repository variables in order (`docs/runbooks/go-live.md`): `PROD_BACKEND_ENABLED=true` (stage 1: backend applied and deployed, web still `PRELAUNCH`, secrets entered, `/api/health` checked) and then `PROD_LAUNCH_MODE=LIVE` (stage 2: the web opens). Backing out after stage 1 resets only `PROD_LAUNCH_MODE`.

Trigger: the first real members or businesses (the club's launch). Checklist (with owner and date per item in `docs/runbooks/go-live.md`):

1. Prod Auth0 tenant (custom domain, Google connection, passwordless email, MFA for admins, breached-password detection) with a **custom email provider** for verification, reset and passwordless emails (Auth0's built-in email service is for testing only; pick a provider with a free tier and record it in `decisions.md`).
2. Apply the prod infrastructure (Atlas project, Container App, Worker, secrets) and set `PROD_BACKEND_ENABLED=true`.
3. Production Mercado Pago credentials, webhook URL and secret; one real low-value subscription tested end to end and refunded.
4. Set `BOOTSTRAP_ADMIN_EMAIL`, sign in, confirm the admin role, then remove the variable.
5. Run `@readonly` automation; confirm alerts reach the owner.
6. Rollback check (promote the previous version) and an Atlas restore test.
7. Legal notices: terms, privacy policy (Ley 25.326), registration of the database with the AAIP, consumer cancellation button ("botón de baja").

## Progressive scaling

| Resource | Start | Trigger | Next step |
|---|---|---|---|
| MongoDB Atlas (prod) | FLEX at go-live (`prod.auto.tfvars`; M0 has no backups; spec 23): daily snapshots, last 8 kept | Throttling, storage near 5 GB or > 5,000 active members | M10 (`atlas_instance_size = "M10"`: continuous backup, point-in-time window 2 days, daily snapshots 7 days, weekly 4 weeks; `modules/data` › `backup`); plan in `docs/runbooks/go-live.md` › Atlas tier plan |
| Container Apps (prod) | 1 replica, 0.5 vCPU / 1 GiB | CPU > 70% sustained 15 min, or p95 SLO burn | Up to 3 replicas (rate limits already shared through MongoDB) |
| Cloudflare Workers | Free (100,000 requests/day) | > 70,000 requests/day for a week | Workers Paid (USD 5/month) |
| Auth0 | Free (25,000 MAU) | > 20,000 monthly active users | Essentials plan |
| Cloudinary | Free credits | > 75% of monthly credits | Plus plan, or move images to Azure Blob Storage |
| Grafana Cloud | Free tier | Ingest limits reached | Pay-as-you-go, or lower trace sampling |

Estimated cost: about USD 0 per month while building (n2a scales to zero), USD 20–50 per month at go-live (prod replica, Atlas Flex, domain), USD 60–120 per month at the 10× step (Atlas M10, Workers Paid, extra replicas). The dominant variable cost is the database tier.

## Rollback

Run `promote.yml` with a previously promoted `version`, `rollback: true` and the target `prod`; it needs @nicanororlando's approval and is verified with `@smoke`/`@readonly`. n2a rolls forward with a revert commit. Database changes are always expand → migrate → contract, so the previous version keeps working. A rollback redeploys artifacts only (infrastructure rolls forward with a PR); procedure in `docs/runbooks/rollback.md`. ⚠️ Pending owner: confirm with the first real rollback.
