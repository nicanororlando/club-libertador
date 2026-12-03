#!/usr/bin/env bash
# Tests the guard of deploy-web.sh on the deployed /config.json, with oras and npx stubbed (no network, no
# credentials). Usage: bash infra/scripts/tests/deploy-web.test.sh (needs jq and tar).
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
work="$here/.deploy-web-test"
rm -rf "$work"
mkdir -p "$work/bin" "$work/bundle" "$work/tmp"
trap 'rm -rf "$work"' EXIT

# The bundle as built: it carries the local config.json the deploy must replace.
echo '{"environment":"local","identityProvider":"local","launchMode":"LIVE"}' > "$work/bundle/config.json"
tar -C "$work/bundle" -czf "$work/web.tar.gz" .

# oras pull <artifact> --output <dir>
cat > "$work/bin/oras" << EOF
#!/usr/bin/env bash
mkdir -p "\$4" && cp "$work/web.tar.gz" "\$4/web.tar.gz"
EOF
# npx --yes --ignore-scripts wrangler@<version> pages deploy <dir> ...
cat > "$work/bin/npx" << EOF
#!/usr/bin/env bash
printf '%s\n' "\$*" > "$work/npx-args"
cp "\$6/config.json" "$work/deployed-config.json"
EOF
chmod +x "$work/bin/oras" "$work/bin/npx"

deploy() {
  rm -f "$work/deployed-config.json" "$work/npx-args"
  PATH="$work/bin:$PATH" TMPDIR="$work/tmp" bash "$here/../deploy-web.sh" 'web@sha256:0' pages-project "$1" LIVE 0123abc
}

failures=0
fail() {
  echo "FAIL $1"
  failures=$((failures + 1))
}

refuses() {
  if deploy "$2" > "$work/out" 2>&1; then
    fail "$1: the deploy went ahead"
  elif [ -e "$work/deployed-config.json" ] || ! grep -q '::error::web config' "$work/out"; then
    fail "$1: failed for another reason"
  else
    echo "ok   refuses $1"
  fi
}

deploys() {
  if ! deploy "$2" > "$work/out" 2>&1; then
    fail "$1: refused"
  elif ! jq -e "$3" "$work/deployed-config.json" > /dev/null; then
    fail "$1: unexpected config.json $(cat "$work/deployed-config.json")"
  elif ! grep -Eq -- '^--yes --ignore-scripts wrangler@[0-9]+\.[0-9]+\.[0-9]+ pages deploy ' "$work/npx-args"; then
    fail "$1: wrangler isn't pinned to an exact version without lifecycle scripts"
  else
    echo "ok   deploys $1"
  fi
}

auth0='"auth0Domain":"auth.example","auth0ClientId":"abc","auth0Audience":"https://api.example"'

refuses 'the local environment' "{$auth0,\"environment\":\"local\"}"
refuses 'an unknown environment' "{$auth0,\"environment\":\"staging\"}"
refuses 'a missing environment' "{$auth0}"
refuses 'the local identity provider' "{$auth0,\"environment\":\"n2a\",\"identityProvider\":\"local\"}"
refuses 'a null identity provider' "{$auth0,\"environment\":\"prod\",\"identityProvider\":null}"
refuses 'missing Auth0 settings' '{"environment":"prod"}'

deploys 'n2a without an identity provider' "{$auth0,\"environment\":\"n2a\"}" \
  '.environment == "n2a" and .launchMode == "LIVE" and (has("identityProvider") | not) and .auth0Domain == "auth.example"'
deploys 'prod with Auth0' "{$auth0,\"environment\":\"prod\",\"identityProvider\":\"auth0\"}" \
  '.environment == "prod" and .identityProvider == "auth0" and .launchMode == "LIVE"'

[ "$failures" -eq 0 ] || { echo "$failures failed"; exit 1; }
echo "deploy-web.sh: all checks passed"
