#!/usr/bin/env bash
# Blocks an apply whose saved plan deletes or replaces a data store (infra.overview.instructions.md: replacing or
# destroying data needs an ADR, a backup and explicit approval). Usage: plan-guard.sh <planfile> [allow]
# Run from the environment root after `terraform plan -out=<planfile>`.
set -euo pipefail

plan_file="${1:?usage: plan-guard.sh <planfile> [allow]}"
allow="${2:-false}"
data_stores='^(mongodbatlas_project|mongodbatlas_advanced_cluster|mongodbatlas_database_user|azurerm_key_vault|azurerm_log_analytics_workspace)$'

risky="$(terraform show -json "$plan_file" | jq -r --arg re "$data_stores" '
  .resource_changes[]?
  | select(.type | test($re))
  | select(.change.actions | index("delete"))
  | "\(.address) (\(.change.actions | join("/")))"')"

summary="${GITHUB_STEP_SUMMARY:-/dev/null}"
if [ -z "$risky" ]; then
  echo "No data store is deleted or replaced." | tee -a "$summary"
  exit 0
fi

{
  echo "### ⚠️ Data store deleted or replaced"
  echo '```'
  echo "$risky"
  echo '```'
} | tee -a "$summary"

if [ "$allow" = "true" ]; then
  echo "Allowed explicitly for this run (ADR and backup confirmed by the approver)."
  exit 0
fi
echo "::error::The plan deletes or replaces a data store; re-run with the explicit approval input after an ADR and a backup."
exit 1
