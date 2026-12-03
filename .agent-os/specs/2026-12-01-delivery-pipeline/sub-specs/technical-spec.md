# Technical Spec: Delivery Pipeline

## Requirements

### deploy.yml (from `.github/templates/workflows/deploy.yml`)

- Replace `<app>` with the subdomain URLs of `delivery.md` (`https://n2a.clublibertador.com`); concurrency group `deploy`, one run at a time.
- `security`: `uses: ./.github/workflows/security.yml`.
- `build` (needs security), per component:
  - web: `npm ci`, gate, `npm run build`, `tar` of `dist/` pushed with `oras` as `ghcr.io/nicanororlando/club-libertador-web:${sha}`; SBOM + provenance attestations on the digest.
  - club-api: gate, `docker build --build-arg SOURCE_REVISION=${sha}`, Trivy image scan (HIGH/CRITICAL blocks), push `ghcr.io/nicanororlando/club-api:${sha}`, SBOM + provenance.
- `infra-n2a`: OIDC login (`AZURE_CLIENT_ID` of n2a), `terraform -chdir=infra/envs/n2a init && apply -auto-approve` (`infra-apply.yml` of spec 04 stays for pre-merge applies).
- `deploy-n2a` (environment `n2a`): `gh attestation verify` for both artifacts; api: `az containerapp update --image …:${sha}` plus Container App secrets from the environment's secrets (`MONGODB_URI` comes from Terraform; `MERCADOPAGO_*`, `CLOUDINARY_URL`, `AUTH0_MGMT_*`, `VAPID_*` when they exist), wait for the new revision to be healthy; web: pull the artifact, write `dist/config.json` from the environment variables (`AUTH0_DOMAIN`, `AUTH0_SPA_CLIENT_ID`, `AUTH0_AUDIENCE`, `environment`, `launchMode: "LIVE"`), `wrangler pages deploy --project-name clublibertador-n2a --branch main`.
- `verify-n2a`: `uses: ./.github/workflows/automation.yml` with `target-env: n2a`, `grep: '@smoke|@regression'`, `expected-version: ${sha}`.
- `dast-n2a`: ZAP baseline against `https://n2a.clublibertador.com` with the edge access header(s) and `.zap/rules.tsv`; a step checks the report lists app URLs with 200.
- Deploy marker: post an annotation to Grafana (`GRAFANA_ANNOTATION_TOKEN`) with env and SHA.

### promote.yml (from `.github/templates/workflows/promote.yml`, lean mode)

- Delete `deploy-n1`, `verify-n1`, `perf-n1`; `target` options `[prod]`; `deploy-prod` needs only `check`.
- `deploy-prod` (environment `prod`, reviewers @nicanororlando, `main` only): `terraform -chdir=infra/envs/prod apply` with `backend_enabled = vars.PROD_BACKEND_ENABLED == 'true'` (edge only before go-live); web deploy always, with `config.json` `launchMode: "PRELAUNCH"` while the backend is disabled and `"LIVE"` after (spec 08); API deploy only when the backend is enabled.
- `verify-prod`: automation `--grep @readonly`, plus `--grep-invert @backend` while the backend is disabled; `expected-version` only when the backend is enabled.
- Rollback: `rollback: true` + `version` redeploys that SHA (prod still approved) and verifies with `@smoke` (`@readonly` in prod).

### Repository settings (scripted with `gh api` in `scripts/github-settings.sh`, idempotent, run once by the owner)

- Branch protection on `main`: PR required, no force pushes, required checks `web gate`, `club-api gate`, `automation gate`, `infra gate`, `security / *`.
- Environments: `n2a` (no reviewers), `prod` (reviewer @nicanororlando, `main` only), `automation-n2a`, `automation-prod` (no reviewers, `main` only).
- Variables and secrets by name exactly as `delivery.md` › Variables & secrets (values entered by the owner).

### Observability (`infra/modules/observability`, provider `grafana`)

- Grafana Cloud stack (free tier) with an OTLP endpoint; dashboard "club-api" (requests, p95 latency per route, 4xx/5xx, 401/403/429 counts, outbox lag, deploy annotations); alert rules per `delivery.md` › Observability (SLO burn rate 99.9%/p95 500 ms, redemption verify p95 300 ms, hourly prod smoke failure, webhook failures, 401/403/429 spikes) routed to `nicanororlando@gmail.com`.
- Browser errors from the `web` error reporter go to `POST /api/v1/client-errors` (spec 07), which logs them through the API's OTLP exporter, so the Grafana token is never shipped to the browser.
- Runbooks in `docs/runbooks/` (one per alert: meaning, first checks, rollback link).

## Affected Components

- Repository CI/CD (`.github/workflows/`), `infra` (observability module), `docs/runbooks/`.

## Existing Pattern Reuse

- Templates in `.github/templates/workflows/`; `automation.yml` from spec 03; `security.yml` from spec 05.

## Security

- Assets: deploy identities, environment secrets, artifacts. Mitigations: OIDC only (no cloud keys in GitHub), provenance verified before every deploy (A08), prod approval and `main`-only (A01), minimal workflow permissions (A02), secrets only in environment scopes. Verified by: a run deploying an unattested digest fails `gh attestation verify` (tested once on a scratch tag).

## Delivery

- New names for `delivery.md`: `GRAFANA_CLOUD_TOKEN` (secret, infra), `GRAFANA_ANNOTATION_TOKEN` (secret, deploy/promote), `CLOUDFLARE_PAGES_TOKEN` scope noted under `CLOUDFLARE_API_TOKEN`.

## Instruction Impact

### After implementation

- `copilot-instructions.md` › Environments: link the workflows; `delivery.md`: measured pipeline duration, rollback procedure confirmed, runbook links.

## Open Questions

- The Grafana `web` error path depends on spec 07's `client-errors` endpoint; until then the web error reporter logs to the console only.
