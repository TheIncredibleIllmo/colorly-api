# The Next.js web app on an existing plan: Node, `output: "standalone"`, started with `node server.js`.
# NEXT_PUBLIC_* values are baked in at build time by the pipeline, so they are not settings here.

resource "azurerm_linux_web_app" "this" {
  name                = var.name
  location            = var.location
  resource_group_name = var.resource_group_name
  service_plan_id     = var.service_plan_id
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
    app_command_line                  = "node server.js"
    health_check_path                 = var.health_check_path
    health_check_eviction_time_in_min = 5

    application_stack {
      node_version = var.node_version
    }

    # With Cloudflare in front, only its addresses may ask, so nobody goes around it. Empty: anyone may. Deployments use the
    # scm site, which keeps its own rules (sign-in).
    ip_restriction_default_action = length(var.allowed_ip_ranges) > 0 ? "Deny" : "Allow"

    dynamic "ip_restriction" {
      for_each = var.allowed_ip_ranges
      content {
        name       = "cloudflare-${ip_restriction.key}"
        ip_address = ip_restriction.value
        priority   = 100 + ip_restriction.key
        action     = "Allow"
      }
    }
  }

  lifecycle {
    ignore_changes = [app_settings["WEBSITE_RUN_FROM_PACKAGE"]]
  }
}
