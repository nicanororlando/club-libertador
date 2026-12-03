# Technical Spec: Infrastructure Foundation

## Requirements

- Follow `.github/stacks/infra-terraform/profile.md` › Skeleton and `infra.overview.instructions.md`; hosting per DEC-006, environments and names per `delivery.md` (lean, subdomains).
- Providers pinned with `.terraform.lock.hcl`: `cloudflare`, `azurerm`, `azuread`, `mongodbatlas`, `random`, `tfe`.

### Bootstrap (`infra/bootstrap`, applied once by the owner, documented step by step in `delivery.md` › Bootstrap)

- HCP Terraform organization `clublibertador`, workspaces `n2a` and `prod` with **local execution mode** (state and locking only; plans and applies run in GitHub Actions).
- Azure: resource groups `rg-clublibertador-n2a`, `rg-clublibertador-prod` (Brazil South); an Entra application per environment plus a read-only plan identity, with federated credentials for `repo:nicanororlando/club-libertador:environment:{n2a|prod}` and `:pull_request`; least-privilege role assignments (Contributor on its resource group only; Reader for the plan identity).
- Outputs (no secrets) recorded in `delivery.md`: client ids, tenant id, subscription id.

### Modules (`infra/modules/*`) and environment roots (`infra/envs/{n2a,prod}`)

| Module | Resources |
|---|---|
| `edge` | Cloudflare DNS for `{n2a.}clublibertador.com`; Pages project `clublibertador-{env}` with its custom domain; Worker `api-proxy-{env}` (source `infra/workers/api-proxy/index.js`) on route `{host}/api/*` that forwards to the Container App FQDN, adds `X-Origin-Secret` from a Worker secret binding and strips any client copy; response header transform for HSTS and (n2a) `X-Robots-Tag: noindex, nofollow`; WAF managed free ruleset; n2a only: Access application (email one-time PIN for `nicanororlando@gmail.com`) and a service token for automation/ZAP |
| `runtime` | Log Analytics workspace (30 days), Container Apps environment (consumption), Container App `club-api` (ingress external on 8080 behind the Worker, min replicas 0 on n2a and 1 on prod, max 3, liveness/readiness on `/api/health/live` and `/api/health/ready` (exempt from the origin secret, spec 02), secrets as Container App secrets, GHCR registry credentials), placeholder image until spec 06 |
| `data` | Atlas project `clublibertador-{env}`, M0 cluster in `SA_EAST_1` (AWS), database user scoped to `readWrite@club-libertador` with a generated password, IP access list (see accepted risk) |
| `secrets` | `random_password` for `ORIGIN_SHARED_SECRET` (rotation by `keepers` every 90 days, previous value kept) and `CREDENTIAL_SIGNING_KEY` (used from spec 17); values flow into Container App secrets and the Worker binding, never into outputs |
| `budget` | Azure consumption budget per resource group (n2a USD 10, prod USD 30) with an email alert to the owner |

- `variables.tf` per environment: sizes, replicas, hostnames, `backend_enabled` (n2a `true`; prod `false` until go-live, set from the `PROD_BACKEND_ENABLED` repository variable by the pipeline); `runtime`, `data` (and `auth0`, spec 07) modules use `count = var.backend_enabled ? 1 : 0`, and with the backend disabled the Worker isn't deployed, so `/api/*` on prod returns 404. `{env}.auto.tfvars` without secrets. Secrets that come from outside Terraform (Mercado Pago, Cloudinary, Auth0 Management) are Container App secrets set from GitHub Environment secrets by the pipeline (spec 06), never in tfvars.
- `infra-ci.yml` from `.github/stacks/infra-terraform/ci.yml`: gate + `plan` for n2a and prod on PRs (OIDC plan identity, `TF_API_TOKEN`, Cloudflare and Atlas credentials), plan summary posted to the job summary.
- `infra-apply.yml` (permanent, manual): `workflow_dispatch` from any branch, environment `n2a`, OIDC apply identity, `terraform -chdir=infra/envs/n2a apply`. It applies infrastructure a spec needs before merge (for example the Auth0 tenant in spec 07); `deploy.yml` (spec 06) applies n2a on every merge.

## Affected Components

- infra (infra-terraform) at `infra`: created.

## Existing Pattern Reuse

- Searched for `*.tf`: none. Modules are reused by both environments; `envs/*` only call modules.

## Security

- Assets: cloud identities, origin secret, database credentials. Abuse cases → mitigations, each verified: direct origin call → 403 (automation `security/origin.spec.ts`, n2a); n2a reached by the public → Access login (automation without edge token → 302/403); leaked plan identity → read-only (role assignment test via `az role assignment list` in the verification step); secrets in state → HCP Terraform encrypted state, no secret outputs, `trivy config` clean.
- **Accepted risk (new, DEC-007):** Container Apps consumption has no static egress IP and Atlas M0 has no private endpoints, so the Atlas access list allows `0.0.0.0/0`; mitigated by TLS, a generated 32-character password scoped to one database, and Atlas alerts on auth failures. Revisit at go-live (spec 23); expiry 2027-06-01.

## Delivery

- New names for `delivery.md` › Variables & secrets: `GHCR_PULL_TOKEN` (secret, Container App registry, yearly rotation), `CF_ACCESS_CLIENT_ID`/`CF_ACCESS_CLIENT_SECRET` (secret, `automation-n2a`, if Access needs two headers), `ATLAS_ORG_ID` (variable, infra).
- Automation: `security/origin.spec.ts` (`@smoke @security @readonly`, n2a): `https://{containerAppFqdn}/api/health` → 403; FQDN from `ORIGIN_DIRECT_URL` (variable).

## Instruction Impact

### After implementation

- Record gate duration, state backend facts and resource names in `infra.overview.instructions.md`; outputs (no secrets) in `delivery.md`.

## Open Questions

- Cloudflare Access service tokens: confirm whether the Access application can read a single header (`read_service_tokens_from_header`) so the framework's single `EDGE_ACCESS_HEADER` pair works; otherwise automation and ZAP send `CF-Access-Client-Id` and `CF-Access-Client-Secret` (second pair, spec 03).
- The domain `clublibertador.com` must be bought and its zone added to Cloudflare before the apply; accounts for Azure, Atlas and HCP Terraform must exist.
