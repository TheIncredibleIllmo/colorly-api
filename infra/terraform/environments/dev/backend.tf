# Remote state in the storage account made by bootstrap-dev.sh. The account's name is not committed:
#   terraform init -backend-config=backend.hcl      (copy backend.hcl.example to backend.hcl)
terraform {
  backend "azurerm" {}
}
