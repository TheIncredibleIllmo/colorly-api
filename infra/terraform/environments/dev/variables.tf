variable "location" {
  type        = string
  default     = "mexicocentral"
  description = "Region of the dev resources. Document Intelligence is not offered there and stays where it is."
}

variable "sql_location" {
  type        = string
  default     = null
  description = "Optional region override for Azure SQL when the primary region restricts SQL provisioning."
}

variable "resource_group_name" {
  type        = string
  default     = "colorly-dev"
  description = "The resource group made by hand (docs/devops/azure-dev-resources.md). Terraform reads it, it does not own it."
}

variable "document_intelligence_name" {
  type    = string
  default = "colorly-docint-dev"
}

variable "document_intelligence_resource_group_name" {
  type    = string
  default = "colorly-dev"
}

variable "app_service_sku" {
  type    = string
  default = "B1"
}

variable "sql_admin_login" {
  type      = string
  sensitive = true
}

variable "sql_admin_object_id" {
  type      = string
  sensitive = true
}

variable "entra_instance" {
  type      = string
  sensitive = true
}

variable "entra_tenant_id" {
  type      = string
  sensitive = true
}

variable "entra_api_client_id" {
  type      = string
  sensitive = true
}

variable "entra_web_client_id" {
  type      = string
  sensitive = true
}

variable "entra_api_scope" {
  type    = string
  default = "api://colorly-api/access_as_user"
}

variable "entra_subdomain" {
  type        = string
  default     = null
  description = "Entra External ID tenant subdomain (e.g. colorlydev) or custom URL domain (e.g. sso.colorly.dev) for the browser-visible authorize URL."
}

variable "domain_name" {
  type        = string
  default     = null
  description = "The registered domain, for example colorly.dev. Null until it is bought: no zone, no custom hostnames."
}

variable "enable_custom_domains" {
  type        = bool
  default     = false
  description = "Bind custom hostnames and managed TLS certificates once the domain registrar's nameservers point at Azure DNS."
}

variable "web_hostname_label" {
  type    = string
  default = "dev"
}

variable "api_hostname_label" {
  type    = string
  default = "api-dev"
}

variable "landing_hostname_label" {
  type    = string
  default = "landing-dev"
}

variable "extra_cors_origins" {
  type    = list(string)
  default = []
}

variable "enable_secret_references" {
  type        = bool
  default     = false
  description = "Turn on once the secrets exist in Key Vault: the apps' settings then point at them."
}

variable "sql_allow_azure_services" {
  type        = bool
  default     = false
  description = "true lets any Azure customer's service reach the SQL server's login. Only for the first apply of a new environment, when the apps' addresses are not known yet."
}

variable "alert_emails" {
  type      = list(string)
  default   = []
  sensitive = true
}

variable "budget_amount" {
  type    = number
  default = 20
}

variable "behind_cloudflare" {
  type        = bool
  default     = false
  description = "The domain's nameservers are Cloudflare's: the apps answer only Cloudflare and use its origin certificate."
}

variable "origin_certificate_name" {
  type        = string
  default     = "cloudflare-origin"
  description = "The Cloudflare origin certificate uploaded to the resource group."
}
