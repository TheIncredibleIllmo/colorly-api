# One Linux App Service plan and the .NET API on it. The web app and the Functions app are added to the same plan
# by their own modules, so one plan pays for all of them.

resource "azurerm_service_plan" "this" {
  name                = "${var.name}-plan"
  location            = var.location
  resource_group_name = var.resource_group_name
  os_type             = "Linux"
  sku_name            = var.sku_name
  tags                = var.tags
}

resource "azurerm_linux_web_app" "api" {
  name                = var.api_name
  location            = var.location
  resource_group_name = var.resource_group_name
  service_plan_id     = azurerm_service_plan.this.id
  https_only          = true
  app_settings        = var.app_settings
  tags                = var.tags

  identity {
    type = "SystemAssigned"
  }

  site_config {
    always_on                         = true
    minimum_tls_version               = "1.2"
    ftps_state                        = "Disabled"
    http2_enabled                     = true
    health_check_path                 = "/health/ready"
    health_check_eviction_time_in_min = 5

    application_stack {
      dotnet_version = var.dotnet_version
    }
  }

  lifecycle {
    # The deployment task sets this; Terraform must not undo it.
    ignore_changes = [app_settings["WEBSITE_RUN_FROM_PACKAGE"]]
  }
}
