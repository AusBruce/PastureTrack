# Names and helpers shared by the azure-*.sh scripts. Sourced, never run.
# shellcheck shell=bash disable=SC2034

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

repository="${PASTURETRACK_REPOSITORY:-AusBruce/PastureTrack}"
github_environment=demo
resource_group="${AZURE_RESOURCE_GROUP:-rg-pasturetrack-demo}"
location="${AZURE_LOCATION:-australiaeast}"
environment_name=cae-pasturetrack-demo
app_name="${AZURE_CONTAINER_APP_NAME:-ca-pasturetrack-demo}"
identity_name=id-pasturetrack-github
image_repository=ghcr.io/ausbruce/pasturetrack

die() {
  echo "ERROR: $*" >&2
  exit 1
}

step() {
  echo "== $*"
}

# The subscription is always named and checked, never taken silently from whatever was used last.
use_subscription() { # <subscription id>
  az account set --subscription "$1" || die "cannot select subscription $1; run 'az login' first"
  az group list --query '[0].name' --output none 2>/dev/null ||
    die "the Azure session cannot read subscription $1; run 'az login' again"
  echo "Subscription: $(az account show --query name --output tsv) ($1)"
  echo "Tenant:       $(az account show --query tenantId --output tsv)"
}

require_image_digest() { # <reference>
  [[ "$1" =~ ^$image_repository@sha256:[0-9a-f]{64}$ ]] ||
    die "the image must be $image_repository@sha256:<64 hex digits>, not '$1'"
}

# Azure pulls without credentials, so the image must be readable by anyone before it can be deployed.
require_public_image() { # <reference>
  local path="${image_repository#ghcr.io/}" digest="${1##*@}" token status
  token="$(curl --silent --show-error --max-time 20 "https://ghcr.io/token?scope=repository:$path:pull" |
    sed -n 's/.*"token":"\([^"]*\)".*/\1/p')"
  status="$(curl --silent --output /dev/null --max-time 20 --write-out '%{http_code}' --head \
    --header "Authorization: Bearer $token" \
    --header 'Accept: application/vnd.oci.image.index.v1+json, application/vnd.oci.image.manifest.v1+json, application/vnd.docker.distribution.manifest.v2+json, application/vnd.docker.distribution.manifest.list.v2+json' \
    "https://ghcr.io/v2/$path/manifests/$digest")"
  [[ "$status" == 200 ]] ||
    die "$1 cannot be pulled anonymously (HTTP $status). Make the package public (docs/engineering/azure-deployment.md), then run this again."
}
