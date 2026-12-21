output "name" {
  value = azurerm_linux_web_app.this.name
}

output "id" {
  value = azurerm_linux_web_app.this.id
}

output "default_hostname" {
  value = azurerm_linux_web_app.this.default_hostname
}

output "principal_id" {
  value = azurerm_linux_web_app.this.identity[0].principal_id
}

output "custom_domain_verification_id" {
  value = azurerm_linux_web_app.this.custom_domain_verification_id
}
