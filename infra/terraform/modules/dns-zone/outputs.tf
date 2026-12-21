output "name" {
  value = azurerm_dns_zone.this.name
}

output "name_servers" {
  description = "Enter these as the domain's custom nameservers at GoDaddy."
  value       = azurerm_dns_zone.this.name_servers
}
