# infra

Terraform for Club Libertador (component `infra`, profile `infra-terraform`; rules in `.github/instructions/infra.*.instructions.md`). Hosting per DEC-006, environments per DEC-004 (lean: n2a and prod), state in HCP Terraform.

```
bootstrap/           One-time root applied by the owner: HCP workspaces, resource groups, OIDC identities, zone-wide
                     Cloudflare settings (modules/zone), GitHub environments and branch protection; verify.ps1 checks it
modules/edge         Pages project + domain, DNS, api-proxy Worker on {host}/api/*, Access (n2a), Auth0 CNAME
modules/zone         Zone settings, response-header transform (noindex), Free Managed WAF ruleset (bootstrap only)
modules/runtime      Log Analytics, Container Apps environment, club-api Container App (Key Vault secret references)
modules/data         Atlas project, cluster (M0 / FLEX / M10+ with backups), scoped database user, access list (DEC-007)
modules/secrets      Key Vault, generated secrets with quarterly rotation, placeholders for owner-set secrets
modules/auth0        Tenant settings, Universal Login (es), connections, API, apps, club-claims Action, users
modules/observability Grafana folder, dashboard, alert rules, email receiver
modules/budget       Monthly Azure budget with email alerts
envs/n2a, envs/prod  Thin roots (identical main.tf, variables.tf, outputs.tf); differ only in <env>.auto.tfvars
workers/api-proxy    Worker source (adds X-Origin-Secret, 404 envelope while the backend is disabled)
scripts/             Pipeline helpers: plan-guard.sh, deploy-api.sh, deploy-web.sh, annotate-deploy.sh
```

## Gate (from `infra/`)

```bash
terraform fmt -check -recursive
tflint --init && tflint --recursive --config "$(pwd)/.tflint.hcl"
for root in envs/n2a envs/prod bootstrap; do terraform -chdir=$root init -backend=false && terraform -chdir=$root validate; done
for dir in bootstrap envs/n2a envs/prod modules/auth0 modules/data modules/edge modules/observability modules/runtime; do terraform -chdir=$dir init -backend=false && terraform -chdir=$dir test; done   # mocked providers
trivy config --severity HIGH,CRITICAL --exit-code 1 .
bash scripts/tests/deploy-web.test.sh   # the deployed /config.json guard, with stubbed oras and npx (needs jq)
```

Applies run only in the pipeline (`deploy.yml` n2a, `promote.yml` prod, `infra-apply.yml` manual n2a), except `bootstrap/`, which the owner applies once ([docs/runbooks/go-live-owner-checklist.md](../docs/runbooks/go-live-owner-checklist.md)).
