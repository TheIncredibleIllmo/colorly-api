# The Functions app (catalog import). On a dedicated plan: in dev it shares the App Service plan with the API and the
# web app, so it adds no cost. Its host storage is reached with the app's managed identity, not a key.

resource "azurerm_storage_account" "host" {
  name                            = var.storage_account_name
  location                        = var.location
  resource_group_name             = var.resource_group_name
  account_tier                    = "Standard"
  account_replication_type        = "LRS"
  min_tls_version                 = "TLS1_2"
  allow_nested_items_to_be_public = false
  tags                            = var.tags
}

resource "azurerm_linux_function_app" "this" {
  name                          = var.name
  location                      = var.location
  resource_group_name           = var.resource_group_name
  service_plan_id               = var.service_plan_id
  storage_account_name          = azurerm_storage_account.host.name
  storage_uses_managed_identity = true
  https_only                    = true
  # Azure keeps the Application Insights connection string in the site config, not among the app settings, so it is
  # set there; leaving it in app_settings made every plan want to move it.
  app_settings = { for key, value in var.app_settings : key => value if key != "APPLICATIONINSIGHTS_CONNECTION_STRING" }
  tags         = var.tags

  identity {
    type = "SystemAssigned"
  }

  site_config {
    always_on           = true
    minimum_tls_version = "1.2"
    ftps_state          = "Disabled"

    application_insights_connection_string = lookup(var.app_settings, "APPLICATIONINSIGHTS_CONNECTION_STRING", null)

    application_stack {
      dotnet_version              = var.dotnet_version
      use_dotnet_isolated_runtime = true
    }
  }

  lifecycle {
    # The zip deploy in the CD pipeline sets both of these itself.
    ignore_changes = [app_settings["WEBSITE_RUN_FROM_PACKAGE"], app_settings["SCM_DO_BUILD_DURING_DEPLOYMENT"]]
  }
}

# The roles the Functions host needs on its own storage account.
resource "azurerm_role_assignment" "host_storage" {
  for_each = toset([
    "Storage Blob Data Owner",
    "Storage Queue Data Contributor",
    "Storage Table Data Contributor",
  ])

  scope                = azurerm_storage_account.host.id
  role_definition_name = each.value
  principal_id         = azurerm_linux_function_app.this.identity[0].principal_id
  principal_type       = "ServicePrincipal"
}
