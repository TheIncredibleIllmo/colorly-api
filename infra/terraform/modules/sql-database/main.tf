# Azure SQL server with Microsoft Entra-only authentication (no SQL logins, so no password to keep), one database,
# and firewall rules for the App Service apps' own addresses (or, for a first apply, for any Azure service).
#
# The apps' managed identities become database users in a separate, one-time step that needs the Entra admin
# (CREATE USER ... FROM EXTERNAL PROVIDER); see infra/terraform/README.md.

resource "azurerm_mssql_server" "this" {
  name                          = var.server_name
  resource_group_name           = var.resource_group_name
  location                      = var.location
  version                       = "12.0"
  minimum_tls_version           = "1.2"
  public_network_access_enabled = true
  tags                          = var.tags

  azuread_administrator {
    login_username              = var.admin_login
    object_id                   = var.admin_object_id
    azuread_authentication_only = true
  }
}

resource "azurerm_mssql_firewall_rule" "app" {
  for_each         = toset(var.allowed_ip_addresses)
  name             = "app-${replace(each.value, ".", "-")}"
  server_id        = azurerm_mssql_server.this.id
  start_ip_address = each.value
  end_ip_address   = each.value
}

resource "azurerm_mssql_firewall_rule" "azure_services" {
  count            = var.allow_azure_services ? 1 : 0
  name             = "AllowAzureServices"
  server_id        = azurerm_mssql_server.this.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

resource "azurerm_mssql_database" "this" {
  name                 = var.database_name
  server_id            = azurerm_mssql_server.this.id
  sku_name             = var.sku_name
  max_size_gb          = var.max_size_gb
  storage_account_type = "Local"
  zone_redundant       = false
  tags                 = var.tags


  short_term_retention_policy {
    retention_days = var.backup_retention_days
  }
}
