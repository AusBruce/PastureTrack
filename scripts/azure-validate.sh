#!/usr/bin/env bash
# Checks the infrastructure code without changing anything.
#   scripts/azure-validate.sh                      compile and lint only; needs no sign-in
#   scripts/azure-validate.sh --image <ref@digest> also ask Azure to validate and preview it
# The second form needs a signed-in CLI and the resource group, and fails if anything would be deleted.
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

step "Compile and lint the Bicep files"
for file in "$root"/infra/*.bicep; do
  # A warning fails the check: the linter's warnings are mostly real mistakes.
  output="$(az bicep build --file "$file" --stdout 2>&1 >/dev/null)" || die "$output"
  if grep -E '(^|: )(Warning|Error) ' <<<"$output"; then
    die "$file has findings"
  fi
  echo "ok: ${file#"$root"/}"
done

[[ -n "$image" ]] || exit 0
require_image_digest "$image"

step "Validate against $resource_group"
az deployment group validate --resource-group "$resource_group" \
  --template-file "$root/infra/main.bicep" --parameters image="$image" appName="$app_name" --output none

step "Preview the changes (what-if)"
preview="$(mktemp)"
trap 'rm -f "$preview"' EXIT
az deployment group what-if --resource-group "$resource_group" \
  --template-file "$root/infra/main.bicep" --parameters image="$image" appName="$app_name" \
  --no-pretty-print --output json >"$preview"
python3 -I - "$preview" <<'PY'
import json, sys

changes = json.load(open(sys.argv[1], encoding="utf-8")).get("changes") or []
for change in changes:
    print(f'{change["changeType"]:>12}  {change["resourceId"].split("/providers/")[-1]}')
if any(change["changeType"] == "Delete" for change in changes):
    sys.exit("ERROR: the deployment would delete a resource. Nothing was changed.")
PY
