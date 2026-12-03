# Technical Spec: Data Retention

## Requirements

### Retention table (`security.md` §3, replacing the "Retention" bullet)

| Data | Module | Period | Action |
|---|---|---|---|
| Members | members | while the account exists | deleted on account deletion (spec 10) |
| Billing subscriptions and payments | billing | 10 years after the payment (Código Civil y Comercial, art. 328) | delete; member already anonymized on account deletion |
| Mercado Pago notifications | billing | 180 days | TTL (spec 09) |
| Businesses and promotions | catalog | while the business exists; deleted promotions 12 months | delete `DELETED`/`ENDED` promotions older than 12 months (and their images) |
| Redemptions | redemption | 24 months | anonymize `memberId`, `memberDisplayName`, `credentialId` |
| Credentials, pairing codes, limit claims | redemption | minutes to the promotion's end | TTL (specs 17, 18, 21) |
| Revoked counter devices | redemption | 90 days after revocation | delete |
| Push subscriptions | notifications | until unsubscribed or 5 failures; idle 180 days | delete |
| Notification log | notifications | 30 days | TTL (spec 20) |
| Deletion records | members | 400 days after completion | TTL (spec 10) |
| Application logs and traces | platform | 30 days | Log Analytics and Grafana retention (specs 04, 06) |

### club-api

- `IRetentionJob` per module (`Name`, `RunAsync(now, ct)` returning counts), executed by one `RetentionScheduler` at 02:30 business time under a job lock; each job processes in batches of 500 with a time budget of 5 minutes per run and resumes the next night.
- Metrics `retention_processed_total{job,action}`, `retention_job_failures_total{job}`; alert on any failure and on `memberDeletions` incomplete for more than 24 hours (spec 10 records).
- Anonymization of redemptions keeps aggregates correct (counts by business, promotion and day are unchanged; unit tests compare aggregates before and after).

## Affected Components

- club-api (members, billing, catalog, redemption, notifications retention jobs), `security.md`, observability alert rules (infra).

## Existing Pattern Reuse

- Job lock and `BusinessTime` (spec 02); TTL indexes already declared by specs 09, 10, 17, 18, 20.

## Open Questions

- Confirm the 10-year period for payment records with an accountant before go-live (Argentine bookkeeping rules).
