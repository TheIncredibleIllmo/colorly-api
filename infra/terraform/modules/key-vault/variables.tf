variable "name" {
  type        = string
  description = "Globally unique, 3 to 24 characters."
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "soft_delete_retention_days" {
  type    = number
  default = 7
}

variable "purge_protection_enabled" {
  type        = bool
  default     = false
  description = "Off in dev so a deleted vault can be recreated at once; on in prod."
}

variable "tags" {
  type    = map(string)
  default = {}
}
