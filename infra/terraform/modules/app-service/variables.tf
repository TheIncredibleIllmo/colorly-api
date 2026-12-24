variable "plan_name" {
  type        = string
  description = "Name of the App Service plan (CAF: asp-<workload>-<env>-<region>-<instance>)."
}

variable "api_name" {
  type        = string
  description = "Name of the API web app; its default host name is <api_name>.azurewebsites.net, so it must be globally unique."
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "sku_name" {
  type        = string
  default     = "B1"
  description = "B1 is the cheapest tier that supports a custom domain with a free managed certificate."
}

variable "dotnet_version" {
  type    = string
  default = "10.0"
}

variable "app_settings" {
  type    = map(string)
  default = {}
}

variable "tags" {
  type    = map(string)
  default = {}
}

variable "allowed_ip_ranges" {
  type        = list(string)
  default     = []
  description = "The only address ranges that may call the app. Empty lets everyone in."
}
