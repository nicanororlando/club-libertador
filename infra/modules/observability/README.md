# modules/observability

Grafana Cloud objects for one environment (the stack itself is created when signing up): folder `club-libertador <env>`, dashboard `club-api (<env>)` (requests, 5xx ratio, p95 per route, 401/403/429, denials by code, outbox failures by event, members created, running version, redemptions by result and verify p95, credentials issued, credential and redemption 5xx, web push by outcome, Mercado Pago webhooks and API errors, retention processed and failures, deploy markers tagged `deploy` + env), an email receiver, and 15 alert rules:

| Rule | Signal | Severity |
|---|---|---|
| `slo-burn-rate-fast` / `-slow` | 5xx burn rate 14.4× (1 h and 5 m) / 6× (6 h and 30 m) | page |
| `api-latency-p95` | p95 of `/api` > 500 ms for 10 m | ticket |
| `redemption-verify-latency` | p95 of `POST /api/v1/redemptions` > 300 ms for 10 m | ticket |
| `redemption-errors` / `credential-issuance-errors` | 5xx > 1% and ≥ 3 in 10 m on `POST /api/v1/redemptions` / `POST /api/v1/users/me/credential` | page |
| `redemption-invalid-credentials-spike` | ≥ 30 `credential_invalid` redemptions in 10 m | ticket |
| `push-send-failures` | ≥ 20 failed web push sends and > 20% of sends in 1 h | ticket |
| `mercadopago-webhook-failures` | ≥ 3 non-2xx webhook responses in 15 m | page |
| `billing-webhook-signature-failures` | ≥ 3 `invalid_signature` webhooks in 15 m | ticket |
| `mercadopago-api-errors` | ≥ 5 failed Mercado Pago calls in 15 m | ticket |
| `auth-denials-spike` | > 200 responses 401/403/429 in 10 m | ticket |
| `retention-job-failures` | `retention_job_failures_total` or the `Retention job failed` logs in 26 h | ticket |
| `account-deletion-failures` | outbox give-ups of `MemberDeletionRequested` or the `Account deletion incomplete/overdue` logs in 26 h | ticket |
| `outbox-backlog` | any outbox give-up in 1 h, ≥ 3 failed dispatch passes or ≥ 50 handler retries in 15 m | page |

Every rule links `docs/runbooks/<rule>.md` (the module test checks the file exists). Metrics come from club-api's OpenTelemetry export (`job="club-api"`, `deployment_environment`); log-based conditions query Loki (`loki_datasource_uid`, labels `service_name`, `deployment_environment`). Thresholds are variables. There was no outbox backlog gauge when the rule was written, so `outbox-backlog` uses failures and retries as proxies; club-api now exports `club_api_outbox_pending` (cached count, refreshed every 30 s; same value on every instance, so aggregate with `max()`), a candidate for a direct threshold.
