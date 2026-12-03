#!/usr/bin/env bash
# Deploys one club-api image (by digest) to the environment's Container App and waits for a healthy revision.
# Usage: deploy-api.sh <image@sha256:...> <container-app> <resource-group>   (after azure/login)
set -euo pipefail

image="${1:?image@digest}"
app="${2:?container app name}"
rg="${3:?resource group}"

case "$image" in
  *@sha256:*) ;;
  *) echo "::error::Deploy by digest only (got $image)"; exit 1 ;;
esac

az containerapp update --name "$app" --resource-group "$rg" --image "$image" --only-show-errors --output none

for _ in $(seq 1 60); do
  read -r latest ready state < <(az containerapp show --name "$app" --resource-group "$rg" \
    --query "[properties.latestRevisionName, properties.latestReadyRevisionName, properties.provisioningState]" -o tsv | tr '\n' ' ')
  if [ "$state" = "Succeeded" ] && [ -n "$latest" ] && [ "$latest" = "$ready" ]; then
    running="$(az containerapp revision show --name "$app" --resource-group "$rg" --revision "$latest" \
      --query "properties.template.containers[0].image" -o tsv)"
    if [ "$running" = "$image" ]; then
      echo "Revision $latest is ready with $image"
      exit 0
    fi
  fi
  if [ "$state" = "Failed" ]; then
    echo "::error::Container App provisioning failed"
    exit 1
  fi
  sleep 10
done

echo "::error::Revision didn't become ready within 10 minutes"
exit 1
