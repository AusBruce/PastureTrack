#!/usr/bin/env bash
# One-time setup, run by a person who owns the subscription. Safe to run again.
#   scripts/azure-bootstrap.sh --subscription <id> [--budget-email <address>] [--what-if]
# Creates the resource group, the identity GitHub Actions signs in as, its role assignments on that
# resource group only, an optional budget alert, and the GitHub "demo" environment with its settings.
# It deploys no application and stores no password or client secret anywhere.
set -euo pipefail

# shellcheck source=scripts/azure-common.sh
source "$(dirname "$0")/azure-common.sh"

subscription=""
budget_email=""
preview=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --subscription) subscription="${2:?--subscription needs an id}" && shift 2 ;;
    --budget-email) budget_email="${2:?--budget-email needs an address}" && shift 2 ;;
    --what-if) preview=true && shift ;;
    *) die "unknown argument '$1'" ;;
  esac
done
[[ -n "$subscription" ]] || die "usage: scripts/azure-bootstrap.sh --subscription <id> [--budget-email <address>] [--what-if]"

step "Check the tools and sign-ins"
command -v az >/dev/null || die "the Azure CLI is not installed"
command -v gh >/dev/null || die "the GitHub CLI is not installed"
gh auth status >/dev/null 2>&1 || die "run 'gh auth login' first"
use_subscription "$subscription"

step "Check resource providers"
for provider in Microsoft.App Microsoft.ManagedIdentity Microsoft.Consumption; do
  state="$(az provider show --namespace "$provider" --query registrationState --output tsv)"
  if [[ "$state" != Registered ]]; then
    $preview && { echo "$provider: $state (would be registered)" && continue; }
    az provider register --namespace "$provider" --wait
    state=Registered
  fi
  echo "$provider: $state"
done

# The claim is read from GitHub rather than assumed: a repository using immutable subjects carries
# the owner and repository ids in it, and Azure compares it exactly.
step "Read the token subject GitHub will send"
prefix="$(gh api "repos/$repository/actions/oidc/customization/sub" \
  --jq 'if .use_default != true then "custom" elif .use_immutable_subject == true then .sub_claim_prefix else "repo:'"$repository"'" end')"
[[ "$prefix" == repo:* ]] || die "the repository customises its token subject; set up the credential by hand"
subject="$prefix:environment:$github_environment"
echo "$subject"

step "Resource group $resource_group"
if [[ "$(az group exists --name "$resource_group")" == true ]]; then
  owner="$(az group show --name "$resource_group" --query 'tags.project' --output tsv)"
  [[ "$owner" == pasturetrack ]] ||
    die "$resource_group exists and is not tagged project=pasturetrack; it is not reused"
  echo "Already exists."
elif $preview; then
  echo "Would be created in $location. The rest cannot be previewed until it exists."
  exit 0
else
  az group create --name "$resource_group" --location "$location" \
    --tags project=pasturetrack purpose=public-demo --output none
  echo "Created."
fi

parameters=(identityName="$identity_name" federatedSubject="$subject" budgetContactEmail="$budget_email")
# A budget's start date cannot change, so an existing one keeps its own.
started="$(az consumption budget show --resource-group "$resource_group" \
  --budget-name budget-pasturetrack-demo --query 'timePeriod.startDate' --output tsv 2>/dev/null || true)"
[[ -n "$started" ]] && parameters+=(budgetStartDate="${started:0:10}")

step "Identity, federated credential, role assignments and budget"
if $preview; then
  az deployment group what-if --resource-group "$resource_group" \
    --template-file "$root/infra/bootstrap.bicep" --parameters "${parameters[@]}"
  exit 0
fi
client_id="$(az deployment group create --name pasturetrack-bootstrap --resource-group "$resource_group" \
  --template-file "$root/infra/bootstrap.bicep" --parameters "${parameters[@]}" \
  --query 'properties.outputs.clientId.value' --output tsv)"
[[ -n "$client_id" ]] || die "the deployment returned no client id"
[[ -n "$budget_email" ]] && echo "Budget alert configured. It warns; it does not stop spending."

step "GitHub environment '$github_environment', deployable from main only"
gh api --method PUT "repos/$repository/environments/$github_environment" --input - >/dev/null <<'JSON'
{ "deployment_branch_policy": { "protected_branches": false, "custom_branch_policies": true } }
JSON
if ! gh api "repos/$repository/environments/$github_environment/deployment-branch-policies" \
  --jq '.branch_policies[].name' | grep -qx main; then
  gh api --method POST "repos/$repository/environments/$github_environment/deployment-branch-policies" \
    -f name=main -f type=branch >/dev/null
fi

# Identifiers rather than passwords. They are kept as secrets so that a public log does not show them.
set_secret() { printf '%s' "$2" | gh secret set "$1" --repo "$repository" --env "$github_environment"; }
set_variable() { gh variable set "$1" --repo "$repository" --env "$github_environment" --body "$2"; }
set_secret AZURE_CLIENT_ID "$client_id"
set_secret AZURE_TENANT_ID "$(az account show --query tenantId --output tsv)"
set_secret AZURE_SUBSCRIPTION_ID "$subscription"
set_variable AZURE_RESOURCE_GROUP "$resource_group"
set_variable AZURE_LOCATION "$location"
set_variable AZURE_CONTAINER_APP_NAME "$app_name"

step "Done. Deploy with: gh workflow run deploy.yml --repo $repository --ref main"
