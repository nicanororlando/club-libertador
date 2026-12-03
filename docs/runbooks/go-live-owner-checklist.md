# Go-live owner checklist

Everything that needs the owner's own accounts, in order. Nothing here is done by an agent or a pipeline without these steps. Names of secrets and variables match `.agent-os/product/delivery.md` › Variables & secrets; values never go into the repository. Use MFA on every account (`security.md` §2).

Legend: **[now]** needed for n2a · **[go-live]** prod backend launch (spec 23) · **[later]** optional or when the feature arrives.

## 1. Accounts

- [ ] **[now] Domain:** buy `clublibertador.com` (Cloudflare Registrar keeps the zone in the same account) or add the zone to Cloudflare and point the registrar's nameservers to it.
- [ ] **[now] Cloudflare:** free plan; Zero Trust → create the team (free plan, up to 50 users) so Access works, but don't add the "One-time PIN" login method by hand (Terraform creates it); note the **account id** (`CLOUDFLARE_ACCOUNT_ID`).
- [ ] **[now] Azure:** a subscription where you are Owner (bootstrap creates role assignments and a custom role); note the **subscription id**. Consider a subscription-level budget alert too.
- [ ] **[now] HCP Terraform:** organization `clublibertador`; create the workspace **`bootstrap`** by hand with Settings → Execution Mode → **Local**.
- [ ] **[now] MongoDB Atlas:** an organization (free); note the **organization id** (`ATLAS_ORG_ID`). Keep "Require IP access list for the Atlas Administration API" off (GitHub runners have no fixed IP).
- [ ] **[now] Auth0:** tenant `clublibertador-n2a` ([auth0-setup.md](auth0-setup.md) steps 1–2).
- [ ] **[now] Grafana Cloud:** free account; stack `clublibertador` (URL `https://clublibertador.grafana.net`; if it differs, update `grafana_url` in both tfvars and the `GRAFANA_URL` variable).
- [ ] **[now] Mercado Pago:** developer account with **test** credentials and a test webhook secret (n2a never uses production credentials); create a test buyer and test seller for the n2a sandbox checklist (spec 09 task 4.2).
- [ ] **[now] Cloudinary:** account (n2a folder `clublibertador/n2a`; prod uses `clublibertador/prod` in the same or a separate account). Copy the **API environment variable** (`cloudinary://<api_key>:<api_secret>@<cloud_name>`) from the Console dashboard: it is the `cloudinary-url` secret.
- [ ] **[later] Google Cloud:** OAuth client for the Google connection ([auth0-setup.md](auth0-setup.md) step 4).

## 2. Tokens to create

| Token | Where to create | Scope | Stored as |
|---|---|---|---|
| Cloudflare bootstrap token | My Profile → API Tokens | Zone `clublibertador.com`: Zone Read, Zone Settings Edit, Zone WAF Edit, Transform Rules Edit; Account Settings Read | Local shell only (`CLOUDFLARE_API_TOKEN` while running bootstrap) |
| Cloudflare pipeline tokens (two: one for n2a, one for prod) | My Profile → API Tokens | Account: Cloudflare Pages Edit, Workers Scripts Edit, Access: Apps and Policies Edit, Access: Service Tokens Edit, Access: Organizations, Identity Providers, and Groups Edit, Account Settings Read; Zone `clublibertador.com`: Zone Read, DNS Edit, Workers Routes Edit | Secret `CLOUDFLARE_API_TOKEN` of the environment `n2a` (first token) and of `prod` (second token) |
| HCP Terraform tokens (one per environment) | Organization settings → Teams → team token (Essentials plan or higher: a team `ci-<env>` with write access to the workspace `<env>` only); on the free plan User settings → Tokens | The workspace of that environment (free plan: your user, see the note below) | Secret `TF_API_TOKEN` of the environments `n2a` and `prod` |
| Atlas API keys (two: one for n2a, one for prod) | Organization → Access Manager → API Keys | Organization Project Creator (a key owns only the project it creates) | Secrets `MONGODB_ATLAS_PUBLIC_KEY`, `MONGODB_ATLAS_PRIVATE_KEY` of the environments `n2a` and `prod` |
| Auth0 Terraform client | Tenant → Applications (M2M `terraform`) | Management API ([auth0-setup.md](auth0-setup.md)) | Environment `n2a` secrets `AUTH0_TF_CLIENT_ID`, `AUTH0_TF_CLIENT_SECRET` (prod at go-live) |
| Grafana Terraform tokens (one per environment) | Stack → Administration → Service accounts (`terraform-n2a`, `terraform-prod`, role Admin) | Folders, dashboards, alerting | Secret `GRAFANA_CLOUD_TOKEN` of the environments `n2a` and `prod` |
| Grafana annotation token | Service account `deploy-annotations`, role Editor | Annotations | Environment `n2a` and `prod` secret `GRAFANA_ANNOTATION_TOKEN` |
| Grafana OTLP token | Stack → OpenTelemetry → Configure (access policy with metrics, logs, traces write) | OTLP ingest | Key Vault secret `otel-exporter-otlp-headers` (value `Authorization=Basic%20<base64 instance:token>`); endpoint → `otel_exporter_otlp_endpoint` in the tfvars |
| GitHub token for bootstrap | Settings → Developer settings → fine-grained token on `club-libertador` | Administration, Environments, Secrets, Variables: read and write | Local shell only (`GITHUB_TOKEN` while running bootstrap) |
| GHCR pull token (only if the packages stay private) | Classic PAT with `read:packages` | Container Apps pulls `club-api` | Key Vault secret `ghcr-pull-token`; set `ghcr_username = "nicanororlando"` in the tfvars (yearly rotation) |

Infrastructure credentials are **environment** secrets, never repository secrets: a repository secret is readable by every workflow on every branch, outside the `prod` reviewer and `main`-only rule (`verify.ps1` fails if one of them is a repository secret). Use a different token in each environment, so the prod one is only reachable through an approved job on `main`.

- [ ] ⚠️ Pending owner (security review SR-01): the `n2a` environment accepts any branch (`infra-apply.yml`, pull-request plans), so its tokens should not be able to change prod. The Atlas keys above already are separate. Two platforms can't separate them on the current plans; choose and record the decision in `decisions.md`: **HCP Terraform** free plan has one owners team, so a user token reads both states (options: Essentials team tokens per workspace, or a second free organization for the n2a state); **Cloudflare** Pages and Workers permissions are account-wide and both hosts share the zone (options: a second Cloudflare account for n2a, or accept the risk).

## 3. Bootstrap (once, from your machine)

```bash
terraform login                      # HCP Terraform
az login && az account set --subscription <subscription id>
export CLOUDFLARE_API_TOKEN=<bootstrap token> GITHUB_TOKEN=<bootstrap github token>
export TF_VAR_azure_subscription_id=<subscription id> TF_VAR_cloudflare_account_id=<account id> TF_VAR_atlas_org_id=<org id>
terraform -chdir=infra/bootstrap init
terraform -chdir=infra/bootstrap plan    # review: 2 resource groups, identities, roles, workspaces, zone settings, GitHub settings
terraform -chdir=infra/bootstrap apply
pwsh infra/bootstrap/verify.ps1          # after section 4; re-run until it passes
```

- [ ] Bootstrap applied; it creates: HCP workspaces `n2a`/`prod` (local execution), `rg-clublibertador-{n2a,prod}` (Brazil South), identities `id-club-api-{env}`, Entra apps `github-clublibertador-{n2a,prod}` with GitHub OIDC federation (subject `environment:<env>` only; no identity for pull requests), zone settings (SSL strict, HTTPS only, TLS 1.2+, HSTS, `noindex` on n2a, Free Managed WAF ruleset), GitHub environments `n2a`, `prod` (your approval, `main` only), `automation-n2a`, `automation-prod` (`main` only), branch protection on `main` (the component gates, the scanners, and the SAST and dependency-review jobs that run: CodeQL and dependency review by default, semgrep with `-var codeql_enabled=false`) and the variables `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `CLOUDFLARE_ACCOUNT_ID`, `ATLAS_ORG_ID`, `CODEQL_ENABLED`, `GHAS_ENABLED`, environment variable `AZURE_CLIENT_ID`.
- [ ] Note: branch protection and environment reviewers on a **private** repository need GitHub Pro (or a public repository). Merge PRs with squash or merge commits (signed by GitHub: `main` requires signed commits).
- [ ] Record the outputs (`terraform -chdir=infra/bootstrap output`, no secrets) in `delivery.md` › Bootstrap.

## 4. GitHub secrets and variables

```bash
gh secret set <NAME> [--env <environment>]    # prompts for the value
gh variable set <NAME> [--env <environment>] --body <value>
```

| Scope | Secrets | Variables |
|---|---|---|
| Repository | none (no infrastructure credential is a repository secret) | `GRAFANA_URL`; `PROD_BACKEND_ENABLED` then `PROD_LAUNCH_MODE=LIVE` only at go-live ([go-live.md](go-live.md)). Bootstrap sets the Azure, Cloudflare and Atlas ids and `CODEQL_ENABLED`/`GHAS_ENABLED` (security.yml) |
| `n2a` | `TF_API_TOKEN`, `CLOUDFLARE_API_TOKEN`, `MONGODB_ATLAS_PUBLIC_KEY`, `MONGODB_ATLAS_PRIVATE_KEY`, `GRAFANA_CLOUD_TOKEN` (the n2a set), `AUTH0_TF_CLIENT_ID`, `AUTH0_TF_CLIENT_SECRET`, `GRAFANA_ANNOTATION_TOKEN`; later `AUTH0_GOOGLE_CLIENT_SECRET`, `AUTH0_EMAIL_PROVIDER_API_KEY` | `AZURE_CLIENT_ID` (bootstrap) |
| `prod` | `TF_API_TOKEN`, `CLOUDFLARE_API_TOKEN`, `MONGODB_ATLAS_PUBLIC_KEY`, `MONGODB_ATLAS_PRIVATE_KEY`, `GRAFANA_CLOUD_TOKEN` (the prod set), `GRAFANA_ANNOTATION_TOKEN`; at go-live `AUTH0_TF_CLIENT_ID`, `AUTH0_TF_CLIENT_SECRET`, `AUTH0_EMAIL_PROVIDER_API_KEY`, `AUTH0_GOOGLE_CLIENT_SECRET` | `AZURE_CLIENT_ID` (bootstrap) |
| `automation-n2a` | `AUTOMATION_USER`, `AUTOMATION_PASSWORD`, `AUTOMATION_ADMIN_USER`, `AUTOMATION_ADMIN_PASSWORD`, `AUTOMATION_ADMIN_TOTP_SECRET`, `AUTOMATION_AUTH0_MGMT_CLIENT_ID`, `AUTOMATION_AUTH0_MGMT_CLIENT_SECRET`, `EDGE_ACCESS_HEADER`, `EDGE_ACCESS_TOKEN` (section 6) | `ORIGIN_DIRECT_URL` |
| `automation-prod` | `AUTOMATION_USER`, `AUTOMATION_PASSWORD` (go-live) | — |

## 5. Confirm the committed settings

Edit with a PR (non-secret values live in `infra/envs/<env>/<env>.auto.tfvars`):

- [ ] `auth0_tenant_domain` (region suffix), `auth0_custom_domain` (empty if no card on the Auth0 account), `grafana_url`.
- [ ] `otel_exporter_otlp_endpoint` (Grafana OTLP endpoint; set `otel-exporter-otlp-headers` in Key Vault in §6 first or together: the placeholder header is accepted but rejected by Grafana).
- [ ] VAPID (web push) — **private key first:** generate one pair per environment (`npx web-push generate-vapid-keys --json`; never reuse the n2a pair in prod), set `vapid-private-key` in Key Vault (§6), then in a PR set `vapid_public_key` (87 characters, starts with `B`) **and** `vapid_private_key_in_key_vault = true`. The plan refuses a public key without the flag, because club-api refuses to start with a public key and no matching private key. Keep the private key only in Key Vault (and a password manager); changing the pair later invalidates every browser subscription.
- [ ] `ghcr_username` (only with private packages).
- [ ] `bootstrap_admin_email` (n2a: your email; remove after the first admin exists).

## 6. First n2a apply and secrets in Key Vault

1. [ ] Run **infra-apply** (Actions → infra-apply → Run workflow on `main`). The first run creates the Container App with a public placeholder image (its revision is unhealthy until the first deploy: expected), the Atlas project, Key Vault, Auth0 tenant objects, Pages project, Worker and Access.
2. [ ] Set the external secret values in Key Vault (placeholders until then; Terraform never reads or reverts them). The placeholders pass club-api's startup checks, so the API runs, but payments and image uploads answer 503 and pushes stay off until the real values exist:

   ```bash
   kv=$(terraform -chdir=infra/envs/n2a output -raw key_vault_name)
   for name in mercadopago-access-token mercadopago-webhook-secret cloudinary-url vapid-private-key otel-exporter-otlp-headers ghcr-pull-token; do
     az keyvault secret set --vault-name "$kv" --name "$name" --value "<value>" --output none
   done
   az containerapp revision restart --name club-api-n2a --resource-group rg-clublibertador-n2a \
     --revision "$(az containerapp show --name club-api-n2a --resource-group rg-clublibertador-n2a --query properties.latestRevisionName -o tsv)"
   ```

   | Secret | Value |
   |---|---|
   | `mercadopago-access-token` | Mercado Pago → Your integrations → the application → **Test credentials** → Access token (`TEST-…`); prod: production credentials |
   | `mercadopago-webhook-secret` | Same application → Webhooks → the secret signature (`x-signature`); one per environment |
   | `cloudinary-url` | `cloudinary://<api_key>:<api_secret>@<cloud_name>` |
   | `vapid-private-key` | The private key of the environment's VAPID pair (§5) |
   | `otel-exporter-otlp-headers` | `Authorization=Basic%20<base64 instance:token>` (§2) |
   | `ghcr-pull-token` | Only with private packages |

   Generated by Terraform, nothing to do: `mongodb-uri`, `auth0-mgmt-client-secret` (M2M `club-api-management`; `AUTH0_MGMT_DOMAIN` is `auth0_tenant_domain`), `origin-shared-secret(-previous)` and `credential-signing-key(-previous)` (quarterly rotation, see Rotation).

   (`ghcr-pull-token` only with private packages; otherwise make the packages `club-api` and `club-libertador-web` public in GitHub → Packages after the first deploy.)
3. [ ] **Mercado Pago webhook (n2a):** in the test application → Webhooks, set the URL `https://n2a.clublibertador.com/api/v1/billing/webhooks/mercadopago` with the subscription (preapproval) and payment topics. The path is already bypassed from Cloudflare Access (`access.bypass_paths` in `n2a.auto.tfvars`; Mercado Pago can't pass Access); the API verifies the signature. Send a test notification from the Mercado Pago panel: Grafana → "Mercado Pago webhooks by result" shows `accepted` (an `invalid_signature` means the secret differs, [billing-webhook-signature-failures](billing-webhook-signature-failures.md)). Then run the spec 09 sandbox checklist (subscribe with trial, pause 2 months, resume, plan change to BUSINESS, cancel) and one real call against the test API.
4. [ ] Copy the automation and edge-access credentials ([automation-accounts.md](automation-accounts.md)).
5. [ ] Merge to `main` (or re-run the last `deploy` run): `deploy.yml` builds, applies n2a, deploys and verifies. Check: `https://n2a.clublibertador.com` asks for the Access email PIN; behind it `/api/health` returns 200 with the commit SHA, HSTS and `X-Robots-Tag: noindex`; `ORIGIN_DIRECT_URL/api/health` returns 403.
6. [ ] `pwsh infra/bootstrap/verify.ps1` passes.
7. [ ] **Cloudinary (n2a):** as a business owner on n2a, upload a promotion image (jpg/png/webp, ≥ 800 px wide, 16:9): it appears under `clublibertador/n2a` in the Cloudinary Media Library.

## 7. Auth0, admin and automation

- [ ] Verify sign-in on n2a with email + password and email code ([auth0-setup.md](auth0-setup.md) › Verify).
- [ ] Sign in with your `BOOTSTRAP_ADMIN_EMAIL` account (verified email) → admin within 5 minutes → next sign-in asks for MFA.
- [ ] Grant complimentary access to `automation@…` and admin to `automation-admin@…`, enroll its OTP ([automation-accounts.md](automation-accounts.md)).
- [ ] Set `AUTOMATION_AUTH0_MGMT_CLIENT_ID` / `_SECRET` (Terraform outputs `automation_management_client_id` / `_secret`) and the variable `AUTOMATION_AUTH0_MGMT_DOMAIN` (= `auth0_tenant_domain`, for example `clublibertador-n2a.us.auth0.com`) in `automation-n2a`.
- [ ] **[later]** Google connection ([auth0-setup.md](auth0-setup.md) step 4) and a custom email provider (step 5).

## 8. Observability

- [ ] Grafana → Alerting → Contact points → `owner-email-n2a` → **Test**: the email arrives (delivery-pipeline task 1.4).
- [ ] The dashboard `club-api (n2a)` shows requests and a deploy marker after a deploy, and the new panels (redemptions, credentials, push, Mercado Pago, retention) fill in after using those features.
- [ ] The log-based alerts (`retention-job-failures`, `account-deletion-failures`, `outbox-backlog`) read Loki with the data source uid `grafanacloud-logs`; if the stack's Loki uid differs (Connections → Data sources), set `loki_datasource_uid` in the observability module call.
- [ ] n2a alert rules are created paused; unpause one temporarily to test a real alert if needed ([go-live.md](go-live.md) checklist item 9).
- [ ] GitHub → Settings → Notifications: email for failed workflow runs (the hourly prod smoke, [prod-smoke-failed.md](prod-smoke-failed.md)).

## 9. n2a checks before go-live

- [ ] **Real phones** (spec 17, 18, 20): on n2a, the live credential QR scanned with the native camera of an iPhone (iOS Safari + Camera) and an Android phone (Chrome, and Samsung Internet if available) opens `/r/<token>` on a paired counter phone and redeems; the two words typed on `/mostrador` redeem; push notifications arrive on Android Chrome and on an iPhone with the app installed to the home screen (iOS 16.4+). Record the results in `web.overview.instructions.md` › Common issues.
- [ ] **Two-word pairs:** review a sample of 100 pairs from the word lists (`services/club-api/src/ClubLibertador.Api/Modules/Redemption/Features/Credentials/Words/`) for offensive, confusing or look-alike combinations; remove words with a PR (spec 17 task 1.2).
- [ ] **Synthetic members for k6** (spec 23): on n2a, run the capacity seed (`POST /api/v1/admin/seed?profile=capacity` as admin) and create the k6 accounts: 200 entitled synthetic members (complimentary CUSTOMER) for `ACCESS_TOKENS` and at least 5 business owners with a visible promotion without a redemption limit for `OWNER_TOKENS` (Auth0 users `k6-member-NNN@clublibertador.com`, `k6-owner-NN@…`; passwords only in your password manager). Pass the tokens with `-e` from your machine, never in files (`delivery.md` › Automation). Then run `automation/perf/suite.js` (200 VUs × 10 min) and record the results in spec 23 task 2.
- [ ] **Accountant:** confirm in writing that payment records (Mercado Pago payment and subscription ids, amounts, dates) must be kept **10 years** (Código Civil y Comercial, art. 328) and nothing longer applies; record the answer in `security.md` §3 (removes "to confirm") — the billing retention job deletes them after 10 years.

## 10. Prod before go-live (pre-launch)

- [ ] Run **promote** with a SHA that passed `deploy`, approve it: prod applies only its edge (Pages, Worker answering `/api/*` with 404, DNS) and budget, deploys the web bundle in `PRELAUNCH` mode and runs `@readonly` without `@backend`.
- [ ] Run **promote** again with an older SHA and `rollback` ✔ to confirm the rollback path ([rollback.md](rollback.md)).

## 11. Go-live (spec 23, [go-live.md](go-live.md))

- [ ] Decide the email provider (free tier, for example Brevo or Resend; append the decision to `decisions.md`), create its account, verify `clublibertador.com` and add its SPF/DKIM/DMARC records; API key → `prod` secret `AUTH0_EMAIL_PROVIDER_API_KEY`, settings → `auth0_email_provider` in `prod.auto.tfvars`.
- [ ] Prod Auth0 tenant `clublibertador` with custom domain, custom email provider, Google, breached-password detection (check the plan includes it; otherwise set `auth0_breached_password_detection = false`), Terraform client in the `prod` environment (prod is planned only inside that environment: `infra-ci.yml` from `main`, and `promote.yml`).
- [ ] Review DEC-007 (Atlas open access list, expires 2027-06-01): keep it with FLEX (Atlas alerts on authentication failures) or pay for static egress (about USD 30/month); record the outcome in `decisions.md`. Prod starts on Atlas **FLEX** (`prod.auto.tfvars`, daily snapshots); M10 is the next step ([go-live.md](go-live.md) › Atlas tier plan).
- [ ] **Stage 1:** repository variable `PROD_BACKEND_ENABLED=true`, then **promote**: creates Atlas FLEX, Key Vault, Container App (1 replica), Auth0 objects and the Grafana alerts; the web stays `PRELAUNCH`.
- [ ] Prod Key Vault secrets (§6 table, with **production** values): Mercado Pago production access token and webhook secret, Cloudinary (`clublibertador/prod`), OTLP headers, VAPID private key of a new prod pair. Then a PR to `prod.auto.tfvars`: `vapid_private_key_in_key_vault = true`, `vapid_public_key`, `otel_exporter_otlp_endpoint`, `bootstrap_admin_email`; merge and promote.
- [ ] **Mercado Pago production webhook:** URL `https://clublibertador.com/api/v1/billing/webhooks/mercadopago` (subscription and payment topics) in the production application; no Access bypass needed (prod is public).
- [ ] **Stage 2:** repository variable `PROD_LAUNCH_MODE=LIVE`, then **promote** the same version: the web opens sign-in and plans.
- [ ] Copy the prod automation account to `automation-prod`; remove `bootstrap_admin_email` after the first admin exists.
- [ ] The go-live checklist in [go-live.md](go-live.md) (legal, real charge and refund, real-phone redemption, rollback and restore drills, test alert, security review), each with owner and date.

## 12. Decisions to approve

- [x] **DEC-011** (accepted 2026-12-03): club-api secrets in Azure Key Vault through a managed identity (instead of plain Container App secrets), zone-wide Cloudflare settings owned by `infra/bootstrap`, repository settings as Terraform. Approve by changing its status to Accepted.

## Rotation

| What | How | When |
|---|---|---|
| Origin secret, credential signing key | Automatic: Terraform regenerates one slot at the first apply of each calendar quarter; club-api accepts current and previous | Quarterly (`security.md`) |
| Cloudflare Access service token | `terraform apply -replace=module.edge.cloudflare_zero_trust_access_service_token.automation[0]` through a PR/infra-apply, then copy `EDGE_ACCESS_TOKEN` again | Yearly (token duration 8760 h) |
| GHCR pull token | New PAT → `az keyvault secret set … ghcr-pull-token` | Yearly |
| Mercado Pago access token, webhook secret | Regenerate in the Mercado Pago application → `az keyvault secret set` (`mercadopago-access-token`, `mercadopago-webhook-secret`) → `az containerapp revision restart`; webhooks signed with the old secret fail until the restart ([billing-webhook-signature-failures.md](billing-webhook-signature-failures.md)) | On suspicion or staff change |
| Cloudinary API secret | Cloudinary → Settings → API Keys: create a new key, set `cloudinary-url`, restart the revision, then delete the old key | Yearly or on suspicion |
| VAPID key pair | Only if the private key leaks: a new pair invalidates every browser subscription (members re-enable push). Set `vapid-private-key` and `vapid_public_key` in the same promotion | Never by schedule |
| Automation passwords | Bump `automation_password_version` ([automation-accounts.md](automation-accounts.md)) | When needed |
| Provider tokens (Cloudflare, Atlas, HCP, Auth0, Grafana) | Create a new token, update the GitHub secret, revoke the old one | Yearly or on suspicion |
