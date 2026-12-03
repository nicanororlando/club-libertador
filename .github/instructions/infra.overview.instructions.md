---
applyTo: "infra/**"
---

# infra — Stack Overview (`infra-terraform`)

Infrastructure as code for `clublibertador` on `cloudflare + azure + mongodb-atlas + auth0` (`brazilsouth (Azure), sa-east-1 (Atlas)`; state in `HCP Terraform (one workspace per environment)`), following `.github/playbooks/hosting.md` and `.agent-os/product/delivery.md`.

## Commands

Run from `infra`.

```bash
terraform fmt -recursive                                           # format
tflint --init && tflint --recursive --config "$(pwd)/.tflint.hcl"  # lint (without --config, --recursive skips the shared rules)
terraform -chdir=envs/n2a init -backend=false && terraform -chdir=envs/n2a validate
terraform -chdir=envs/n2a test                                     # mocked providers, no credentials (every folder with tests/*.tftest.hcl: bootstrap, envs/*, modules/*)
trivy config --severity HIGH,CRITICAL .                            # IaC misconfiguration scan
bash scripts/tests/deploy-web.test.sh                              # script tests (stubbed oras and npx; needs jq)
```

The whole gate takes about 3.5 minutes locally with cached providers (tests dominate). Plans with real credentials run only in `infra-ci.yml`, inside the GitHub environment of the root (n2a on pull requests; prod from `main`, manually, with the `prod` approval); apply happens **only in the pipeline** (`terraform.yml` called by `deploy.yml` and `infra-apply.yml` for n2a, `promote.yml` for prod; lean mode, no n1), never from a laptop. The exception is `bootstrap/`, applied once by the owner (`delivery.md` › Bootstrap).
## Layout

```
bootstrap/          One-time owner root: HCP workspaces, resource groups, OIDC identities, zone settings, GitHub settings; verify.ps1
modules/{name}/     Reusable module: main.tf, variables.tf (typed, validated, described), outputs.tf, versions.tf, README.md, tests/
envs/n2a|prod/      Thin roots: backend.tf (HCP workspace), versions.tf (providers), main.tf (module calls only, identical in
                    both), variables.tf, outputs.tf, {env}.auto.tfvars (no secrets), tests/, .terraform.lock.hcl (committed)
workers/api-proxy/  The /api/* Worker source
scripts/            Pipeline helpers (plan-guard, deploy-api, deploy-web, annotate-deploy)
```

Modules: `edge` (Pages, DNS, Worker, Access, Auth0 CNAME), `zone` (zone-wide settings; bootstrap only, one ruleset per phase per zone), `runtime` (Container Apps), `data` (Atlas), `secrets` (Key Vault), `auth0`, `observability` (Grafana), `budget`.

## State and names

- HCP Terraform organization `clublibertador`, workspaces `bootstrap` (made by hand), `n2a`, `prod`, local execution (state and locking only); token `TF_API_TOKEN` → `TF_TOKEN_app_terraform_io`.
- Azure: `rg-clublibertador-<env>`, `club-api-<env>`, `cae-clublibertador-<env>`, `log-clublibertador-<env>`, `kv-clublib-<env>-<suffix>`, identity `id-club-api-<env>`; Cloudflare: Pages `clublibertador-<env>`, Worker `api-proxy-<env>`; Atlas: project `clublibertador-<env>`, cluster `club-<env>`; Auth0: tenants `clublibertador-n2a`, `clublibertador`.
- `backend_enabled` gates `runtime`, `data`, `secrets`, `auth0` and `observability` with `count` (prod `false` until go-live, passed as `-var` from `PROD_BACKEND_ENABLED` because `*.auto.tfvars` beats `TF_VAR_*`); `edge` and `budget` always exist. Go-live is two steps: `PROD_BACKEND_ENABLED=true` brings the API up while the web stays `PRELAUNCH`, then `PROD_LAUNCH_MODE=LIVE` opens the web (`docs/runbooks/go-live.md`).
- The `runtime` module rejects local substitute settings (`DevAuth:*`, `MercadoPago:Mode=Fake`, `Media:Mode=Local`, `Seed:OnStartup`, `ASPNETCORE_ENVIRONMENT=Development`; DEC-010). Module behavior is covered by `terraform test` with mocked providers (`tests/*.tftest.hcl` in modules and envs), part of the gate.

## Rules

- Environments differ only in variables (size, scale, access, data); never copy resources between `envs/`
- Pin provider and module versions (`required_providers` with `~>`), commit `.terraform.lock.hcl`
- No secrets in code, tfvars, outputs, or plain state attributes: create secret *containers* here; values are set out-of-band or generated and written straight into the secret store
- Every resource gets the tags `app`, `env`, `component`, `owner`, `cost-center`; every environment has a budget alert
- Least privilege: one workload identity per component, scoped to its own resources; no long-lived keys
- Pipeline credentials (`TF_API_TOKEN`, Cloudflare, Atlas, Grafana, Auth0) are secrets of the `n2a` and `prod` GitHub environments, one set each, never repository secrets; every Terraform run happens inside the environment of its root, and no identity exists for pull requests or jobs without an environment (`bootstrap/verify.ps1` and `bootstrap/tests` check it)
- Data stores: private networking, encryption at rest, backups with retention, deletion protection in prod; replacing or destroying data needs an ADR, a backup, and explicit approval in the plan review
- Observability resources (log workspace, dashboards, alert rules, SLOs) live here as code (`.github/playbooks/observability.md`)
- Prefer additive changes: add new → migrate → remove old in a later release
- club-api secrets are Key Vault references (DEC-011): generated values are written by `modules/secrets` (rotating ones by calendar quarter; the database user's password in `modules/data` rotates with the same period, in place), owner-set values start as a write-only placeholder Terraform never reads; secrets Terraform must pass to a provider use write-only attributes (`*_wo`) with a version number
- `infra/scripts/plan-guard.sh` blocks any apply that deletes or replaces a data store unless the run sets `allow-data-store-replacement`

## Spec & Task Requirements

- A spec needing infrastructure lists the resources, their variables/secrets (names only), and the rollback; the `infra` parent task comes before the app tasks
- The PR shows the n2a `terraform plan` summary; the prod plan is reviewed after the merge, from `main` (`infra-ci.yml` run manually, inside the `prod` environment), before promoting. Any `destroy`/`replace` of a data store is called out
- New outputs consumed by apps become environment configuration, documented in `delivery.md`

## Common Issues

| Symptom | Cause | Fix |
|---|---|---|
| `Error acquiring the state lock` | A previous run died holding the lock | Confirm no run is active, then `terraform force-unlock {lock-id}` |
| Plan shows drift on every run | Values computed by the platform | `lifecycle { ignore_changes = [tags["last-modified"]] }` only for platform-managed attributes, with a comment |
| `tflint --recursive` reports nothing for a rule you expect | Recursive mode resolves `--config` per directory | Pass the absolute path: `tflint --recursive --config "$(pwd)/.tflint.hcl"` |
| A disabled backend still needs provider credentials | Providers of `count = 0` modules are still configured | The `auth0` provider gets a static placeholder token while `backend_enabled = false`; Azure, Atlas and Grafana credentials exist from the bootstrap |
