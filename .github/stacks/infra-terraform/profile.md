# Stack Profile: `infra-terraform`

| Field | Value |
|---|---|
| Id | `infra-terraform` |
| Version | 1.0.0 |
| Kind | infra |
| Summary | Terraform/OpenTofu for the four environments (`n2a`, `n1`, `prod`; local uses containers), on the hosting option chosen per project (`.github/playbooks/hosting.md`) |
| Fits | Every deployed project; component `infra` at `infra/` |
| Detect (existing code) | `*.tf` files with a `backend` block |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name | `infra` |
| `<component-path>` | Folder | `infra` |
| `<app>` | App slug | `nvidia` |
| `<cloud>` | Hosting option from `hosting.md` | `azure` |
| `<region>` | Primary region | `eastus2` |
| `<state-backend>` | Remote state + locking | `azurerm (storage account tfstate<app>)` |

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Layout, commands, rules, spec requirements |
| `definition-of-done.instructions.md` | `<component-path>/**` | Gate and checklist |

## Validation gate

```bash
terraform fmt -check -recursive && tflint --recursive && terraform -chdir=envs/n2a init -backend=false && terraform -chdir=envs/n2a validate && trivy config --severity HIGH,CRITICAL --exit-code 1 .
```

## Skeleton (first spec for this component; after the app skeletons, before the delivery pipeline)

1. Create `modules/` (edge + routing, registry, runtime per component, data stores, secrets container, identities, observability, budget) and `envs/{n2a,n1,prod}/` roots with `backend.tf`, `main.tf` (module calls only), `variables.tf`, `<env>.auto.tfvars` (no secrets)
2. Bootstrap the remote state (`<state-backend>`) once, documented in `delivery.md`; configure GitHub OIDC federation: a read-only plan identity and one apply identity per environment
3. Implement the `hosting.md` contract: same-origin `/api` routing, TLS, header baseline, non-prod SSO/IP restriction plus the edge-access header, `noindex`, DNS for `<app>n2a.com`, `<app>n1.com`, `<app>.com`
4. Copy `ci.yml` to `.github/workflows/<component>-ci.yml`; fill in the `infra-n2a` job in `deploy.yml` and the apply comments in `promote.yml`
5. Apply n2a from the pipeline, verify `/api/health` routing and headers with `automation` (`@security`), then record the outputs (no secrets) in `delivery.md`

## Common issues

| Symptom | Cause | Fix |
|---|---|---|
| `Error acquiring the state lock` | A previous run died holding the lock | Confirm no run is active, then `terraform force-unlock {lock-id}` |
| Plan shows drift on every run | Values computed by the platform | `lifecycle { ignore_changes = [tags["last-modified"]] }` only for platform-managed attributes, with a comment |
