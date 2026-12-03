# Automation accounts

Synthetic, least-privilege accounts the `automation` suite uses per environment (`delivery.md` › Automation). They are created by Terraform (`automation_users` in `infra/envs/<env>/<env>.auto.tfvars`, module `infra/modules/auth0`) with generated passwords; the owner copies the credentials once into the `automation-<env>` GitHub environment.

**Baseline (admin-members spec, task 1.1):** before this change no admin automation account existed; admin API and UI checks could only run locally.

| Key | Email | Environments | Access in club-api | GitHub secrets (`automation-<env>`) |
|---|---|---|---|---|
| `automation` | `automation@clublibertador.com` | n2a, prod | Member with complimentary access (granted by an admin in `/admin/socios`) | `AUTOMATION_USER`, `AUTOMATION_PASSWORD` |
| `automation-admin` | `automation-admin@clublibertador.com` | n2a only | Admin (granted by the owner), MFA with OTP | `AUTOMATION_ADMIN_USER`, `AUTOMATION_ADMIN_PASSWORD`, `AUTOMATION_ADMIN_TOTP_SECRET` |

Prod automation never uses an admin account, and the prod suite is `@readonly`.

Other automation credentials in `automation-n2a`: `EDGE_ACCESS_HEADER` / `EDGE_ACCESS_TOKEN` (Cloudflare Access service token), `AUTOMATION_AUTH0_MGMT_CLIENT_ID` / `_SECRET` (throwaway test users), variable `ORIGIN_DIRECT_URL`.

## Copy the credentials (after the first n2a apply)

From the repository root, signed in with `terraform login` (HCP Terraform) and `gh auth login`:

```bash
cd infra/envs/n2a && terraform init
gh secret set AUTOMATION_USER        --env automation-n2a --body "$(terraform output -json automation_users | jq -r .automation)"
gh secret set AUTOMATION_PASSWORD    --env automation-n2a --body "$(terraform output -json automation_passwords | jq -r .automation)"
gh secret set AUTOMATION_ADMIN_USER     --env automation-n2a --body "$(terraform output -json automation_users | jq -r '."automation-admin"')"
gh secret set AUTOMATION_ADMIN_PASSWORD --env automation-n2a --body "$(terraform output -json automation_passwords | jq -r '."automation-admin"')"
gh secret set AUTOMATION_AUTH0_MGMT_CLIENT_ID     --env automation-n2a --body "$(terraform output -raw automation_management_client_id)"
gh secret set AUTOMATION_AUTH0_MGMT_CLIENT_SECRET --env automation-n2a --body "$(terraform output -raw automation_management_client_secret)"
gh secret set EDGE_ACCESS_HEADER     --env automation-n2a --body "$(terraform output -raw edge_access_header)"
gh secret set EDGE_ACCESS_TOKEN      --env automation-n2a --body "$(terraform output -raw edge_access_token)"
gh variable set ORIGIN_DIRECT_URL    --env automation-n2a --body "$(terraform output -raw origin_direct_url)"
```

The values never appear in logs or files (they go straight from the encrypted HCP Terraform state to GitHub). The Cloudflare Access application reads the service token from the single header `X-Edge-Access-Token` (`read_service_tokens_from_header`), so `EDGE_ACCESS_HEADER_2` / `EDGE_ACCESS_TOKEN_2` stay unset.

## Grant access in the app

1. Sign in to `https://n2a.clublibertador.com` as the owner (the first admin comes from `BOOTSTRAP_ADMIN_EMAIL`).
2. `/admin/socios` → `automation@clublibertador.com` → complimentary access, 24 months, plan PREMIUM (both accounts must have signed in once so their members exist; run the automation `setup` project or sign in manually).
3. `/admin/socios` → `automation-admin@clublibertador.com` → grant admin.

## Enroll the admin account's OTP (admin-members spec, task 1.3)

1. In a private window, sign in as `automation-admin@clublibertador.com` (password from the step above). Because the account is an admin, the `club-claims` Action asks for MFA enrollment.
2. Choose the authenticator app, then "¿No podés escanear el código?" to reveal the **base32 secret**. Store it as `AUTOMATION_ADMIN_TOTP_SECRET` in `automation-n2a` (`gh secret set AUTOMATION_ADMIN_TOTP_SECRET --env automation-n2a`).
3. Finish enrollment with a code generated from that secret (any authenticator app, or `oathtool --totp -b <secret>`). Store the recovery code in your password manager, never in the repository.
4. Verify: sign out and in again; the OTP prompt accepts a code generated from the stored secret, and `/admin` opens.

## Rotation

Bump `automation_password_version` in `infra/envs/<env>/<env>.auto.tfvars` (PR → apply), then repeat the copy commands for the passwords. To re-enroll the OTP, reset the user's MFA in Auth0 (Users → the user → Multi-factor → Reset) and repeat the enrollment.
