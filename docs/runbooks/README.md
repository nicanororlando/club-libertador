# Runbooks

Operational guides for Club Libertador. Alerts come from Grafana Cloud (`infra/modules/observability`) by email to nicanororlando@gmail.com; each alert links its runbook through `runbook_url`.

| Runbook | When |
|---|---|
| [go-live-owner-checklist.md](go-live-owner-checklist.md) | Everything the owner does with their own accounts: accounts, tokens, secrets, variables, apply order |
| [go-live.md](go-live.md) | Prod go-live: the two switches (`PROD_BACKEND_ENABLED`, `PROD_LAUNCH_MODE`), the checklist with owner and date, restore drill, Atlas tier plan |
| [auth0-setup.md](auth0-setup.md) | Creating the Auth0 tenants, the Terraform client, enabling Google |
| [automation-accounts.md](automation-accounts.md) | Synthetic automation accounts (member and admin with OTP), their secrets and rotation |
| [rollback.md](rollback.md) | Rolling prod back to a previous version; rolling n2a forward |
| [slo-burn-rate-fast.md](slo-burn-rate-fast.md) | Alert `slo-burn-rate-fast` (page) |
| [slo-burn-rate-slow.md](slo-burn-rate-slow.md) | Alert `slo-burn-rate-slow` (page) |
| [api-latency-p95.md](api-latency-p95.md) | Alert `api-latency-p95` |
| [redemption-verify-latency.md](redemption-verify-latency.md) | Alert `redemption-verify-latency` |
| [redemption-errors.md](redemption-errors.md) | Alert `redemption-errors` (page) |
| [redemption-invalid-credentials-spike.md](redemption-invalid-credentials-spike.md) | Alert `redemption-invalid-credentials-spike` (security signal) |
| [credential-issuance-errors.md](credential-issuance-errors.md) | Alert `credential-issuance-errors` (page) |
| [push-send-failures.md](push-send-failures.md) | Alert `push-send-failures` |
| [mercadopago-webhook-failures.md](mercadopago-webhook-failures.md) | Alert `mercadopago-webhook-failures` (page) |
| [billing-webhook-signature-failures.md](billing-webhook-signature-failures.md) | Alert `billing-webhook-signature-failures` |
| [mercadopago-api-errors.md](mercadopago-api-errors.md) | Alert `mercadopago-api-errors` |
| [auth-denials-spike.md](auth-denials-spike.md) | Alert `auth-denials-spike` (security signal) |
| [retention-job-failures.md](retention-job-failures.md) | Alert `retention-job-failures` (data protection) |
| [account-deletion-failures.md](account-deletion-failures.md) | Alert `account-deletion-failures` (data protection; procedure in `services/club-api/docs/runbooks/account-deletion.md`) |
| [outbox-backlog.md](outbox-backlog.md) | Alert `outbox-backlog` (page) |
| [prod-smoke-failed.md](prod-smoke-failed.md) | The hourly prod `@readonly` automation run failed (GitHub Actions email) |

## Where to look

- **Dashboard:** Grafana → folder `club-libertador <env>` → `club-api (<env>)`: requests, 5xx ratio, p95 per route, 401/403/429, denials by code, outbox failures by event, running version, redemptions by result and verify p95, credentials issued, credential and redemption 5xx, web push by outcome, Mercado Pago webhooks and errors, retention processed and failures, deploy markers.
- **Logs:** Grafana Explore (Loki, `service_name="club-api"`), or Azure Portal → `club-api-<env>` → Log stream / Log Analytics `log-clublibertador-<env>` (container console logs, 30 days).
- **Pipelines:** GitHub Actions → `deploy` (n2a), `promote` (prod), `automation` (hourly prod, nightly n2a).
- **Edge:** Cloudflare → `clublibertador.com` → Security → Events (WAF), Workers → `api-proxy-<env>` → Metrics.

## Rules while handling an incident

- Never change infrastructure or secrets outside the pipeline; a fix is a PR (or a `promote.yml` rollback).
- Log ids, never personal data. Record anything unusual (break-glass database access, manual steps) in `.agent-os/product/decisions.md`.
- Secrets rotate automatically every calendar quarter (origin secret and credential signing key, current + previous accepted); rotating anything else is described in [go-live-owner-checklist.md](go-live-owner-checklist.md#rotation).
