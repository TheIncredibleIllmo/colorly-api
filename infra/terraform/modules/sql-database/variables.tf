variable "server_name" {
  type        = string
  description = "Globally unique, lower case."
}

variable "database_name" {
  type    = string
  default = "ColorlyDb"
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "admin_login" {
  type        = string
  description = "Display name of the Entra user or group that administers the server."
}

variable "admin_object_id" {
  type        = string
  description = "Object id of that Entra user or group."
}

variable "sku_name" {
  type        = string
  default     = "Basic"
  description = "Basic in dev; Standard or higher in prod."
}

variable "max_size_gb" {
  type    = number
  default = 2
}

variable "backup_retention_days" {
  type        = number
  default     = 7
  description = "Point-in-time restore window: 7 in dev, 35 in prod."
}

variable "tags" {
  type    = map(string)
  default = {}
}
