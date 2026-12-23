output "plan_id" {
  value = azurerm_service_plan.this.id
}

output "api_name" {
  value = azurerm_linux_web_app.api.name
}

output "possible_outbound_ip_addresses" {
  value       = azurerm_linux_web_app.api.possible_outbound_ip_address_list
  description = "Every address an app on this plan can call out from, now or after a restart or a change of size."
}

output "api_id" {
  value = azurerm_linux_web_app.api.id
}

output "api_default_hostname" {
  value = azurerm_linux_web_app.api.default_hostname
}

output "api_principal_id" {
  value = azurerm_linux_web_app.api.identity[0].principal_id
}

output "api_custom_domain_verification_id" {
  value = azurerm_linux_web_app.api.custom_domain_verification_id
}
