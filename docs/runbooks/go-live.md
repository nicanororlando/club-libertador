# Prod go-live

The procedure behind spec 23 (`.agent-os/specs/2026-12-01-capacity-and-go-live`) and `delivery.md` › Prod go-live. Everything that needs the owner's accounts is in [go-live-owner-checklist.md](go-live-owner-checklist.md); this page is the order, the switches and the drills. Infrastructure only changes through `promote.yml` (prod) with @nicanororlando's approval.

## The two switches

| Repository variable | Effect | Set by |
|---|---|---|
| `PROD_BACKEND_ENABLED` = `true` | `promote.yml` plans prod with `-var backend_enabled=true`: Atlas (FLEX), Key Vault, Container App (1–3 replicas), Auth0 prod tenant objects and Grafana alerts; deploys club-api; automation still skips `@backend` | Owner, stage 1 |
| `PROD_LAUNCH_MODE` = `LIVE` | The web bundle is deployed with `launchMode: LIVE` (sign-in, plans, checkout); `@readonly` automation includes `@backend` and checks the promoted version. Ignored while `PROD_BACKEND_ENABLED` isn't `true` | Owner, stage 2 |

Any other value (unset, `PRELAUNCH`, a typo) keeps the prelaunch page. `infra/envs/prod/tests` proves `backend_enabled = false` plans only the edge and the budget.

## Order

1. **Before:** owner checklist §10 (prod Auth0 tenant, email provider with SPF/DKIM/DMARC, Terraform client in the `prod` environment), capacity run on n2a passed (spec 23 task 2), DEC-007 and the email provider decided in `decisions.md`.
2. **Stage 1 — backend, web still PRELAUNCH:** set `PROD_BACKEND_ENABLED=true`, review the prod plan first (GitHub Actions → `infra` → Run workflow on `main` → approve `infra plan (prod)`; creates only, no `destroy`/`replace`), then run **promote** with the version that passed n2a and approve; its job summary shows the plan it applied. The Key Vault starts with placeholders that pass club-api's startup validation, so the revision starts; payments and image uploads answer 503 until the real values exist. The job checks `https://clublibertador.com/api/health` reports the promoted SHA.
3. **Prod secrets:** set the Key Vault values (owner checklist §10): production Mercado Pago access token and webhook secret, Cloudinary, OTLP headers, VAPID private key. Then a PR to `infra/envs/prod/prod.auto.tfvars`: `vapid_private_key_in_key_vault = true`, `vapid_public_key`, `otel_exporter_otlp_endpoint`, `bootstrap_admin_email`. Merge, run **promote** again (new revision reads the secrets).
4. **Mercado Pago:** register the production webhook URL `https://clublibertador.com/api/v1/billing/webhooks/mercadopago` (topics: subscriptions/preapproval and payments) in the production application; its secret is `mercadopago-webhook-secret`. Prod has no Cloudflare Access, so no bypass is needed (n2a's bypass is in `n2a.auto.tfvars`).
5. **Stage 2 — LIVE:** set `PROD_LAUNCH_MODE=LIVE`, run **promote** with the same version. `verify-prod` runs `@readonly` with `@backend` (needs the `automation-prod` secrets).
6. **Checklist** below, then remove `bootstrap_admin_email` (PR + promote).

**Backing out:** set `PROD_LAUNCH_MODE` back to `PRELAUNCH` and promote (the web closes; data stays). Don't set `PROD_BACKEND_ENABLED=false` after stage 1: that plans destroying the Atlas project and Key Vault, which `plan-guard.sh` blocks (and termination/purge protection refuse).

## Checklist (spec 23 task 4; fill owner and date)

| # | Item | Owner | Date |
|---|---|---|---|
| 1 | Legal texts approved, "Borrador" removed (spec 10); AAIP database registration filed; "Botón de baja" visible | @nicanororlando | ⚠️ Pending owner |
| 2 | Accountant confirmed the 10-year retention of payment records (`security.md` §3, spec 22) | @nicanororlando | ⚠️ Pending owner |
| 3 | Stage 1 applied; `/api/health` reports the promoted SHA; headers and `@security` pass | @nicanororlando | ⚠️ Pending owner |
| 4 | Real low-value subscription with a real card, visible in `billingEvents`, then refunded in Mercado Pago | @nicanororlando | ⚠️ Pending owner |
| 5 | Owner's test business pairs a real phone and redeems the owner's credential (QR with the native camera, then the two words); test data removed | @nicanororlando | ⚠️ Pending owner |
| 6 | First admin through `BOOTSTRAP_ADMIN_EMAIL` (MFA enrolled), then the variable removed; automation prod account with complimentary CUSTOMER | @nicanororlando | ⚠️ Pending owner |
| 7 | Rollback drill: promote the previous version with `rollback` ✔ and back ([rollback.md](rollback.md)) | @nicanororlando | ⚠️ Pending owner |
| 8 | Restore drill (below); time to restore recorded in `delivery.md` | @nicanororlando | ⚠️ Pending owner |
| 9 | Test alert end to end: Grafana → Alerting → Contact points → `owner-email-prod` → **Test** (the email arrives); on n2a, unpause `auth-denials-spike`, send 201 unauthenticated requests to `/api/v1/users/me` within 10 minutes (with the edge access header), confirm the alert email and its resolution, pause it again | @nicanororlando | ⚠️ Pending owner |
| 10 | `/agent security-review` on the whole system; high/critical findings fixed | @nicanororlando | ⚠️ Pending owner |
| 11 | DEC-011 approved; DEC-007 reviewed (expires 2027-06-01) | @nicanororlando | ⚠️ Pending owner |

## Restore drill (Atlas FLEX)

FLEX keeps the last 8 daily snapshots (Atlas-managed, taken from 24 hours after the cluster exists; stored in Ireland for São Paulo clusters, an adequate country under Ley 25.326). Restoring needs Project Owner on `clublibertador-prod`.

1. Atlas → `clublibertador-prod` → Backup → `club-prod` → Snapshots → the newest → **Restore** → target: a scratch FLEX cluster created by hand in a scratch project (`clublibertador-restore`), never `club-prod` itself. Start a timer.
2. When it finishes, connect with a temporary read-only user and compare the document counts of the main collections (`db.getCollectionNames().map(c => [c, db[c].estimatedDocumentCount()])`) with prod.
3. Record the time to restore and the snapshot age in `delivery.md` › Prod go-live, then delete the scratch cluster, project and user.
4. A real restore into prod would bring back accounts deleted after the snapshot: re-run the completed deletions (`memberDeletions` with `completedAt` after the snapshot time) before reopening ([account-deletion-failures](account-deletion-failures.md)).

## Atlas tier plan

Variables only; nothing changes until a PR edits `atlas_instance_size` and **promote** applies it.

| Tier | Where | Backups | Trigger to move up | Cost (approx.) |
|---|---|---|---|---|
| `M0` | n2a (and the default) | none | — | free |
| `FLEX` | prod from go-live (`prod.auto.tfvars`) | Atlas-managed daily snapshots, last 8 | throttling (ops/s limit), storage near 5 GB, > 5,000 active members, or the capacity run's p95 fails on database time | USD 8–30/month |
| `M10` | prod, next step | continuous cloud backup: point-in-time window 2 days, daily snapshots 7 days, weekly 4 weeks (`modules/data` › `backup`, at most 28 days by `security.md` §3) | CPU or connections sustained high on M10 | about USD 60–90/month (AWS São Paulo) |

How: a PR changing `atlas_instance_size` (`FLEX` → `M10`); the plan must show an **in-place update** of `module.data[0].mongodbatlas_advanced_cluster.this` plus a new `mongodbatlas_cloud_backup_schedule` (a `replace` is blocked by `plan-guard.sh`). The provider applies only the upgrade in that run (a few minutes of failover; club-api retries); run promote once more if the plan still shows changes. M10 also allows private networking, which can close DEC-007.
