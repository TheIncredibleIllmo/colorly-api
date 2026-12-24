variable "name" {
  type        = string
  description = "Name of the web app; its default host name is <name>.azurewebsites.net, so it must be globally unique."
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "service_plan_id" {
  type = string
}

variable "node_version" {
  type    = string
  default = "24-lts"
}

variable "health_check_path" {
  type        = string
  default     = "/en/login"
  description = "A public page that answers without the API (the root redirects)."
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
