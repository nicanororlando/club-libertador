---
applyTo: "<component-path>/**"
---

# <component> — Stack Overview (`infra-terraform`)

Infrastructure as code for `<app>` on `<cloud>` (`<region>`; state in `<state-backend>`), following `.github/playbooks/hosting.md` and `.agent-os/product/delivery.md`.

## Commands

Run from `<component-path>`.

```bash
terraform fmt -recursive                                           # format
tflint --recursive                                                 # lint
terraform -chdir=envs/n2a init && terraform -chdir=envs/n2a plan   # needs the plan identity
trivy config --severity HIGH,CRITICAL .                            # IaC misconfiguration scan
```

Apply happens **only in the pipeline** (`deploy.yml` for n2a, `promote.yml` for n1/prod), never from a laptop.

## Layout

```
modules/{name}/     Reusable module: main.tf, variables.tf (typed, validated, described), outputs.tf, README.md
envs/n2a|n1|prod/   Thin roots: backend.tf, main.tf (module calls only), variables.tf, {env}.auto.tfvars (no secrets)
```

## Rules

- Environments differ only in variables (size, scale, access, data); never copy resources between `envs/`
- Pin provider and module versions (`required_providers` with `~>`), commit `.terraform.lock.hcl`
- No secrets in code, tfvars, outputs, or plain state attributes: create secret *containers* here; values are set out-of-band or generated and written straight into the secret store
- Every resource gets the tags `app`, `env`, `component`, `owner`, `cost-center`; every environment has a budget alert
- Least privilege: one workload identity per component, scoped to its own resources; no long-lived keys
- Data stores: private networking, encryption at rest, backups with retention, deletion protection in prod; replacing or destroying data needs an ADR, a backup, and explicit approval in the plan review
- Observability resources (log workspace, dashboards, alert rules, SLOs) live here as code (`.github/playbooks/observability.md`)
- Prefer additive changes: add new → migrate → remove old in a later release

## Spec & Task Requirements

- A spec needing infrastructure lists the resources, their variables/secrets (names only), and the rollback; the `infra` parent task comes before the app tasks
- The PR shows the `terraform plan` summary per environment; any `destroy`/`replace` of a data store is called out
- New outputs consumed by apps become environment configuration, documented in `delivery.md`
