#!/usr/bin/env bash
# Deploys one web bundle (OCI artifact by digest) to Cloudflare Pages with the environment's /config.json.
# Usage: deploy-web.sh <artifact@sha256:...> <pages-project> <web-config-json> <LIVE|PRELAUNCH> <commit-sha>
# Needs CLOUDFLARE_API_TOKEN and CLOUDFLARE_ACCOUNT_ID, and `oras login ghcr.io` beforehand.
set -euo pipefail

# Exact version, installed without lifecycle scripts: this step holds the Cloudflare token. Dependabot doesn't track
# it; bump it by hand in a PR (npm view wrangler version).
wrangler_version="4.170.0"

artifact="${1:?artifact@digest}"
project="${2:?pages project}"
web_config="${3:?web config json}"
launch_mode="${4:?LIVE or PRELAUNCH}"
sha="${5:?commit sha}"

case "$launch_mode" in
  LIVE | PRELAUNCH) ;;
  *) echo "::error::launch mode must be LIVE or PRELAUNCH"; exit 1 ;;
esac

# Runtime settings only: the bundle itself is the same in every environment (build once).
config="$(jq -cn --argjson base "$web_config" --arg mode "$launch_mode" '$base + { launchMode: $mode }')"

# The bundle carries the local /config.json (environment and identityProvider "local", DEC-010). A deployed one names
# its environment and signs in with Auth0 only; anything else would route the local sign-in and the fake checkout.
if ! jq -e '
  has("auth0Domain") and has("auth0ClientId") and has("auth0Audience")
  and (.environment == "n2a" or .environment == "prod")
  and ((has("identityProvider") | not) or .identityProvider == "auth0")
' <<< "$config" > /dev/null; then
  echo "::error::web config needs the Auth0 settings, environment n2a or prod, and no identityProvider other than auth0"
  exit 1
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

oras pull "$artifact" --output "$work/artifact"
mkdir -p "$work/dist"
tar -xzf "$work/artifact/web.tar.gz" -C "$work/dist"
printf '%s\n' "$config" > "$work/dist/config.json"

npx --yes --ignore-scripts "wrangler@$wrangler_version" pages deploy "$work/dist" --project-name "$project" --branch main --commit-hash "$sha" --commit-dirty=false
