variable "name" {
  type        = string
  description = "Name of the Function app, globally unique."
}

variable "storage_account_name" {
  type        = string
  description = "Host storage account: 3 to 24 lower-case letters and digits, globally unique."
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
