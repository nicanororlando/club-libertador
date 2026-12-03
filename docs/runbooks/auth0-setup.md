# Auth0 setup (owner)

Auth0 is managed as code by `infra/modules/auth0` (spec 07 task 1). The owner creates the tenant and one Terraform client by hand; everything else (Universal Login in Spanish, connections, API, applications, the `club-claims` Action with MFA for admins, the custom domain, automation users) is applied by the pipeline.

| | n2a (now) | prod (go-live, spec 23) |
|---|---|---|
| Tenant | `clublibertador-n2a` (also serves local development through `web-local`) | `clublibertador` |
| Canonical domain (`auth0_tenant_domain`, `AUTH0_MGMT_DOMAIN`) | `clublibertador-n2a.us.auth0.com` | `clublibertador.us.auth0.com` |
| Custom domain (issuer, `AUTH0_DOMAIN`) | `auth.n2a.clublibertador.com` | `auth.clublibertador.com` |
| API audience (`AUTH0_AUDIENCE`) | `https://n2a.clublibertador.com/api` | `https://clublibertador.com/api` |

## 1. Create the tenant

1. Sign up / sign in at auth0.com with MFA on your account. Create a tenant named `clublibertador-n2a`, region **US** (if you pick another region, the domain changes: update `auth0_tenant_domain` in `infra/envs/n2a/n2a.auto.tfvars`).
2. Environment tag: Development.
3. **Custom domain:** Auth0's free plan allows one custom domain once a credit card is on file (Settings → Billing; nothing is charged on the free plan). Without a card, set `auth0_custom_domain = ""` in the tfvars; then the issuer is the canonical domain and `apps/web/public/_headers` must allow it in `connect-src`/`frame-src` (web component), and silent sign-in after a reload relies on refresh tokens only.

## 2. Create the Terraform client

1. Applications → Create Application → **Machine to Machine** → name `terraform`.
2. Authorize it for the **Auth0 Management API** with these permissions (Terraform manages all of them): `read/create/update/delete:clients`, `read/create/update/delete:client_grants`, `read/update:client_credentials` and `create/delete:client_credentials`, `read/create/update/delete:resource_servers`, `read/create/update/delete:connections`, `read/create/update/delete:actions`, `read/update:triggers`, `read/create/update/delete:users`, `read/create/update/delete:custom_domains`, `read/create/update/delete:email_provider`, `read/create/update:email_templates`, `read/update:guardian_factors`, `read/update:mfa_policies`, `read/update:attack_protection`, `read/update:prompts`, `read/update:branding`, `read/update:tenant_settings`. When in doubt, select all: the client's secret only lives in GitHub.
3. Copy its Client ID and Client Secret into the GitHub environment **n2a**: secrets `AUTH0_TF_CLIENT_ID` and `AUTH0_TF_CLIENT_SECRET`.

## 3. Apply

Run **infra-apply** (Actions → infra-apply → Run workflow, from `main` or the spec branch), or merge to `main` (`deploy.yml` applies n2a). The first apply creates the custom domain, its CNAME in Cloudflare and waits for Auth0 to verify it (up to 15 minutes).

What you get immediately:

- Universal Login (new experience, Spanish) with **email + password** (`Username-Password-Authentication`: policy "good", at least 10 characters, history 5, dictionary and personal-info checks, brute-force protection) and **email code** (passwordless `email`, 6 digits, 5 minutes).
- API `club-api (n2a)` (RS256, 10-minute access tokens, offline access), SPA `web (n2a)` (HTTPS callbacks, refresh-token rotation: 30 days absolute, 7 idle), SPA `web-local (n2a)` (`http://localhost:5173` only), M2M `club-api-management (n2a)` (`read:users update:users delete:users`), M2M `automation-management (n2a)`.
- Action `club-claims` on post-login: adds `https://clublibertador.com/email`, `/email_verified`, `/name`, `/mfa` to the access token and requires MFA (OTP app; email too once a custom email provider exists) when `app_metadata.admin` is true.
- Automation users (`automation@…`, `automation-admin@…`): see [automation-accounts.md](automation-accounts.md).

club-api and the web app get their settings from Terraform: the Container App receives `AUTH0_DOMAIN`, `AUTH0_AUDIENCE`, `AUTH0_MGMT_DOMAIN`, `AUTH0_MGMT_CLIENT_ID` and the management secret (Key Vault), and `deploy.yml` writes `/config.json` from the `web_config` output. Nothing to copy by hand.

**Local development with the real tenant** (optional; DEC-010's local identity provider is the default): `terraform -chdir=infra/envs/n2a output -raw auth0_local_client_id` gives the `web-local` client id for `apps/web/public/config.json` with `identityProvider: "auth0"`.

## 4. Enable Google (later)

The `google-oauth2` connection is prepared but not created while `google_client_id` is empty.

1. Google Cloud Console → APIs & Services → OAuth consent screen (External, app name "Club Libertador", support email, scopes `email`, `profile`) → Credentials → Create OAuth client ID → **Web application**.
2. Authorized redirect URIs: `https://auth.n2a.clublibertador.com/login/callback` and `https://clublibertador-n2a.us.auth0.com/login/callback` (prod: the same with `auth.clublibertador.com` and `clublibertador.us.auth0.com`).
3. Put the **client id** (not secret) in `infra/envs/n2a/n2a.auto.tfvars` → `google_client_id = "…apps.googleusercontent.com"` with a PR.
4. Put the **client secret** in the GitHub environment **n2a** as `AUTH0_GOOGLE_CLIENT_SECRET` (write-only in Terraform: it never reaches the plan or the state).
5. Merge: `deploy.yml` creates the connection and enables it for `web` and `web-local`. Universal Login then shows "Continuar con Google"; the web app can also pass `connection: "google-oauth2"` to `signIn`.
6. Rotate the secret: set the new value in GitHub and bump `google_client_secret_version` in the tfvars.

## 5. Optional: custom email provider

Auth0's built-in sender is for testing (low limits, generic sender). To send verification, password-reset and passwordless emails from `@clublibertador.com` (required for prod at go-live): pick a provider with a free tier supported by Auth0 (for example SendGrid, Mailgun or SparkPost), record it in `decisions.md`, set `auth0_email_provider = { name = "sendgrid", default_from_address = "no-reply@clublibertador.com" }` in the tfvars and the key as `AUTH0_EMAIL_PROVIDER_API_KEY` in the GitHub environment. Terraform then also applies the Spanish templates in `infra/modules/auth0/templates/` and enables the email MFA factor.

## Verify (spec 07 task 1.4)

On `https://n2a.clublibertador.com` (behind Cloudflare Access), "Ingresar" → Universal Login in Spanish: create an account with email + password (verification email arrives), sign out, sign in with an email code, and (once enabled) with Google. `GET /api/v1/users/me` returns the member.

## prod (go-live)

Repeat steps 1–2 in a `clublibertador` tenant (Production tag), store `AUTH0_TF_CLIENT_ID`/`_SECRET` in the **prod** environment (prod is planned and applied only inside that environment, so there is no plan client outside it), set up the email provider, then follow `delivery.md` › Prod go-live.
