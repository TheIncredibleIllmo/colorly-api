# The DNS zone for the domain. The domain is registered at GoDaddy; its nameservers are pointed at this zone's
# name_servers (output) once, by hand, in GoDaddy. After that Terraform owns every record.

resource "azurerm_dns_zone" "this" {
  name                = var.domain_name
  resource_group_name = var.resource_group_name
  tags                = var.tags
}
