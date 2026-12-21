variable "name" {
  type        = string
  description = "Namespace name, globally unique."
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "sku" {
  type    = string
  default = "Basic"
}

variable "queues" {
  type    = list(string)
  default = ["catalog-import", "recipe-conversion"]
}

variable "tags" {
  type    = map(string)
  default = {}
}
