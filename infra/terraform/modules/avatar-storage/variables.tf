variable "name" {
  type        = string
  description = "Storage account name: 3 to 24 lower-case letters and digits, globally unique."
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "containers" {
  type    = list(string)
  default = ["avatars", "brand-logos"]
}

variable "tags" {
  type    = map(string)
  default = {}
}
