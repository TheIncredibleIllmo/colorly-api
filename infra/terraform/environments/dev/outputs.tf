output "api_url" {
  value = "https://${module.api.api_default_hostname}"
}

output "web_url" {
  value = local.web_default_url
}

output "landing_url" {
  value = local.landing_default_url
}

output "key_vault_name" {
  value = module.key_vault.name
}

output "sql_server_fqdn" {
  value = module.sql.server_fqdn
}

output "dns_name_servers" {
  description = "Set these as the custom nameservers of the domain at GoDaddy."
  value       = var.domain_name == null ? [] : module.dns_zone[0].name_servers
}

output "managed_identity_names" {
  description = "Create a database user for each (CREATE USER [name] FROM EXTERNAL PROVIDER); see ../../README.md."
  value       = [module.api.api_name, module.functions.name]
}
