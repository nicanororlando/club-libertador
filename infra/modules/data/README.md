# modules/data

MongoDB Atlas for one environment: project `clublibertador-<env>`, cluster `club-<env>` on AWS `SA_EAST_1`, database user `club-api` with `readWrite` on `club-libertador` only and a generated 32-character password, and the IP access list (`0.0.0.0/0`, accepted risk DEC-007). The `connection_string` output is sensitive and goes straight to Key Vault.

The password rotates every calendar quarter with the other generated secrets: `password_rotation_period` takes `rotation_version` of `modules/secrets`, and a new period regenerates the password at the first apply of the quarter. The user is updated in place (`plan-guard.sh` blocks replacing it, the cluster or the project); in the same apply the new `mongodb-uri` reaches Key Vault and the runtime starts a revision that reads it. Until that revision is up (about a minute), connections already open keep working and new ones from the old revision fail to authenticate; there is no previous password to fall back to. Atlas M0 and FLEX can't alert on failed authentications (that needs M10+), so rotation, TLS and the single-database scope are the mitigations of DEC-007.

Tiers (`instance_size`, `delivery.md` › Progressive scaling; procedure in `docs/runbooks/go-live.md` › Atlas tier plan):

| Tier | Cluster | Backups (`backup` output) |
|---|---|---|
| `M0` | `TENANT` on AWS (n2a) | none (`none`) |
| `FLEX` | `FLEX` on AWS (prod from go-live) | Atlas-managed daily snapshots, last 8 kept (`daily-snapshots-8`) |
| `M10`+ | dedicated three-node replica set | cloud backup with point-in-time restore and `mongodbatlas_cloud_backup_schedule`: `backup` variable, default 2-day PIT window, 7 daily, 4 weekly snapshots; validation caps it at 28 days so deleted personal data leaves the backups within the bound in `security.md` §3 (`continuous-pitr`) |

Moving up a tier is an in-place upgrade (M0 → FLEX → M10); `M2`/`M5` are rejected (replaced by FLEX).
