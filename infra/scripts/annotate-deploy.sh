#!/usr/bin/env bash
# Adds a deploy marker to the Grafana dashboards (tags: deploy, <env>). Skipped when GRAFANA_ANNOTATION_TOKEN or
# GRAFANA_URL isn't configured yet; a failure here never fails the deploy.
# Usage: annotate-deploy.sh <env> <commit-sha> [note]
set -uo pipefail

env_name="${1:?env}"
sha="${2:?sha}"
note="${3:-deploy}"

if [ -z "${GRAFANA_ANNOTATION_TOKEN:-}" ] || [ -z "${GRAFANA_URL:-}" ]; then
  echo "Grafana annotation skipped (GRAFANA_URL or GRAFANA_ANNOTATION_TOKEN not set)."
  exit 0
fi

body="$(jq -n --arg env "$env_name" --arg sha "$sha" --arg note "$note" \
  '{ tags: ["deploy", $env], text: "club-libertador \($note) \($sha[0:12])" }')"

curl -fsS --max-time 15 -X POST "$GRAFANA_URL/api/annotations" \
  -H "Authorization: Bearer $GRAFANA_ANNOTATION_TOKEN" -H 'Content-Type: application/json' \
  -d "$body" > /dev/null || echo "::warning::Grafana annotation failed"
