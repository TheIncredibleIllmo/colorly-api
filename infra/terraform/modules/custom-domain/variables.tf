variable "hostname_label" {
  type        = string
  description = "The part before the domain, for example dev or api-dev."
}

variable "dns_zone_name" {
  type = string
}

variable "dns_zone_resource_group_name" {
  type = string
}

variable "app_name" {
  type = string
}

variable "app_resource_group_name" {
  type = string
}

variable "app_default_hostname" {
  type        = string
  description = "The app's <name>.azurewebsites.net host name."
}

variable "verification_id" {
  type        = string
  description = "The app's custom domain verification id."
}

variable "certificate_id" {
  type        = string
  default     = null
  description = "An App Service certificate to bind. Null makes the free managed one."
}

variable "tags" {
  type    = map(string)
  default = {}
}
