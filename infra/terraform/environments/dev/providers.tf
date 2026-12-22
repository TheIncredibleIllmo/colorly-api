# The subscription comes from ARM_SUBSCRIPTION_ID (and the login from `az login` or the pipeline's service
# connection), never from a committed file.
provider "azurerm" {
  features {}

  # bootstrap-dev.sh registers only the providers this environment uses.
  resource_provider_registrations = "none"

  # Reach storage data (the Functions host account, the containers) with Entra, not account keys.
  storage_use_azuread = true
}
