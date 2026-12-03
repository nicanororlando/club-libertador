# Rollback

## prod: redeploy a previous version

1. Find the last good version: GitHub Actions → `promote` → a successful run titled `promote <sha>` (the full 40-character SHA is the version). Only versions with such a run on `main` can be rolled back to: the workflow refuses any other.
2. Cancel any `promote` run waiting for approval (one promotion at a time).
3. Run **promote** (`workflow_dispatch`): `version` = that SHA, `target` = `prod`, `rollback` = ✔.
4. Approve the `prod` deployment (@nicanororlando).
5. The run verifies provenance, redeploys that SHA's club-api image (when the backend is enabled) and web bundle, adds a `rollback` marker to the dashboard, and runs `@readonly` automation.

What a rollback doesn't do: it never applies Terraform (infrastructure only rolls forward with a PR) and never runs database migrations backwards. Migrations are expand → migrate → contract, so the previous version works with the current data.

## n2a: roll forward

Revert the bad commit with a PR (`git revert <sha>`); the merge runs `deploy.yml` again.

## Infrastructure

Fix forward with a PR (plans for n2a and prod appear on it). If a change must be undone urgently on n2a, run **infra-apply** from the branch with the revert. A plan that deletes or replaces a data store (Atlas project/cluster/user, Key Vault, Log Analytics) is blocked by `infra/scripts/plan-guard.sh` unless the run sets `allow-data-store-replacement` after an ADR and a backup.
