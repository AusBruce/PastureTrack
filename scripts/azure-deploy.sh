#!/usr/bin/env bash
# Deploys one published image to the demonstration and waits until it serves.
#   scripts/azure-deploy.sh --image ghcr.io/ausbruce/pasturetrack@sha256:<digest>
# Needs a signed-in Azure CLI and the resource group made by azure-bootstrap.sh. It previews the
# change first and stops if anything would be deleted. The deployment workflow runs this script.
# The public address is written to standard output as "url=…" and, in Actions, to the step outputs.
set -euo pipefail

# shellcheck source=scripts/azure-common.sh
source "$(dirname "$0")/azure-common.sh"

image=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --image) image="${2:?--image needs a reference}" && shift 2 ;;
    *) die "unknown argument '$1'" ;;
  esac
done
require_image_digest "$image"
require_public_image "$image"

"$root/scripts/azure-validate.sh" --image "$image"

step "Deploy $image"
url="$(az deployment group create --name "pasturetrack-app-$(date -u +%Y%m%d%H%M%S)" \
  --resource-group "$resource_group" --template-file "$root/infra/main.bicep" \
  --parameters image="$image" appName="$app_name" --query 'properties.outputs.url.value' --output tsv)"
[[ "$url" == https://* ]] || die "the deployment returned no address"

step "Wait for the new revision to be ready"
for attempt in $(seq 1 60); do
  # "az resource" is built in; "az containerapp" needs an extension that a runner may not have.
  read -r latest ready deployed < <(az resource show --resource-group "$resource_group" --name "$app_name" \
    --resource-type Microsoft.App/containerApps --api-version 2025-01-01 \
    --query '[properties.latestRevisionName, properties.latestReadyRevisionName, properties.template.containers[0].image]' \
    --output tsv | paste -s -d ' ' -)
  [[ "$latest" == "$ready" ]] && break
  [[ "$attempt" == 60 ]] && die "revision $latest did not become ready; see 'az containerapp logs show' (docs/engineering/azure-deployment.md)"
  sleep 5
done
[[ "$deployed" == "$image" ]] || die "the app runs $deployed, not $image"

echo "revision=$ready"
echo "image=$deployed"
echo "url=$url"
if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
  {
    echo "revision=$ready"
    echo "url=$url"
  } >>"$GITHUB_OUTPUT"
fi
