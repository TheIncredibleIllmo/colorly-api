# One hostname on one App Service app: the DNS records Azure checks, the hostname binding, and the free managed
# certificate, bound with SNI. HTTPS only and TLS 1.2 are already set on the apps themselves.
#
# The records and the binding are in one run because the zone is in Azure DNS. (With DNS at another provider the
# records have to exist first, so the binding runs in a second pass.)

locals {
  hostname = "${var.hostname_label}.${var.dns_zone_name}"
}

resource "azurerm_dns_cname_record" "this" {
  name                = var.hostname_label
  zone_name           = var.dns_zone_name
  resource_group_name = var.dns_zone_resource_group_name
  ttl                 = 300
  record              = var.app_default_hostname
}

resource "azurerm_dns_txt_record" "verification" {
  name                = "asuid.${var.hostname_label}"
  zone_name           = var.dns_zone_name
  resource_group_name = var.dns_zone_resource_group_name
  ttl                 = 300

  record {
    value = var.verification_id
  }
}

resource "azurerm_app_service_custom_hostname_binding" "this" {
  hostname            = local.hostname
  app_service_name    = var.app_name
  resource_group_name = var.app_resource_group_name

  depends_on = [azurerm_dns_cname_record.this, azurerm_dns_txt_record.verification]

  lifecycle {
    # The certificate binding sets these afterwards.
    ignore_changes = [ssl_state, thumbprint]
  }
}

resource "azurerm_app_service_managed_certificate" "this" {
  custom_hostname_binding_id = azurerm_app_service_custom_hostname_binding.this.id
  tags                       = var.tags
}

resource "azurerm_app_service_certificate_binding" "this" {
  hostname_binding_id = azurerm_app_service_custom_hostname_binding.this.id
  certificate_id      = azurerm_app_service_managed_certificate.this.id
  ssl_state           = "SniEnabled"
}
