#!/usr/bin/env bash
# One-time setup of what Terraform cannot create for itself in the `dev` subscription:
#   1. registers the Azure resource providers the dev environment uses;
#   2. creates the storage account and container that hold Terraform's state (Entra access only, no account key).
#
#   ./infra/terraform/bootstrap-dev.sh            dry run: prints the commands and changes nothing
#   ./infra/terraform/bootstrap-dev.sh --apply    runs them
#
# Needs `az login` as a user who can create resources in the subscription and assign roles on the new account
# (Owner, or Contributor plus User Access Administrator). Region: MEXICO_CENTRAL by default; override with LOCATION.
# Nothing here is a secret and nothing is written to a file: the last lines print what to put in backend.hcl.
set -euo pipefail

apply=0
[ "${1:-}" = "--apply" ] && apply=1

location="${LOCATION:-mexicocentral}"
resource_group="${RESOURCE_GROUP:-colorly-dev}"
subscription_id="$(az account show --query id -o tsv)"
# The same four characters infra/terraform/environments/dev/main.tf appends to every global name.
suffix="$(printf '%s' "$subscription_id" | shasum | cut -c1-4)"
state_account="colorlytfstate${suffix}"
container="terraform-state"
me="$(az ad signed-in-user show --query id -o tsv)"

run() {
  echo "+ $*"
  if [ "$apply" = 1 ]; then "$@"; fi
}

echo "Subscription: $(az account show --query name -o tsv)   Region: $location   Resource group: $resource_group"
[ "$apply" = 1 ] || echo "(dry run: nothing is changed; add --apply to run)"
echo

providers=(Microsoft.Web Microsoft.Sql Microsoft.KeyVault Microsoft.ServiceBus Microsoft.Storage Microsoft.Insights
  Microsoft.OperationalInsights Microsoft.Network Microsoft.Consumption Microsoft.CostManagement Microsoft.CognitiveServices)
for provider in "${providers[@]}"; do
  run az provider register --namespace "$provider" --wait
done

run az storage account create --name "$state_account" --resource-group "$resource_group" --location "$location" \
  --sku Standard_LRS --kind StorageV2 --min-tls-version TLS1_2 --allow-blob-public-access false \
  --allow-shared-key-access false --tags app=colorly env=dev
run az role assignment create --assignee-object-id "$me" --assignee-principal-type User \
  --role "Storage Blob Data Contributor" \
  --scope "/subscriptions/$subscription_id/resourceGroups/$resource_group/providers/Microsoft.Storage/storageAccounts/$state_account"
if [ "$apply" = 1 ]; then echo "Waiting for the role to take effect..."; sleep 60; fi
run az storage container create --name "$container" --account-name "$state_account" --auth-mode login

echo
echo "Put this in infra/terraform/environments/dev/backend.hcl (it is not committed):"
cat <<HCL
resource_group_name  = "$resource_group"
storage_account_name = "$state_account"
container_name       = "$container"
key                  = "dev.tfstate"
use_azuread_auth     = true
HCL
