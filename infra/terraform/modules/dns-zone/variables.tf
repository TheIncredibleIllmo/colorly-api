variable "domain_name" {
  type        = string
  description = "The registered domain, for example colorly.dev."
}

variable "resource_group_name" {
  type = string
}

variable "tags" {
  type    = map(string)
  default = {}
}
