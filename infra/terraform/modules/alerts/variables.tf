variable "name_prefix" {
  type        = string
  description = "Prefix for the alert names, e.g. colorly-dev."
}

variable "resource_group_name" {
  type = string
}

variable "emails" {
  type        = list(string)
  description = "Who is emailed when an alert fires."
}

variable "api_id" {
  type        = string
  description = "Resource id of the API App Service."
}

variable "plan_id" {
  type        = string
  description = "Resource id of the App Service plan."
}

variable "database_id" {
  type        = string
  description = "Resource id of the SQL database."
}

variable "tags" {
  type    = map(string)
  default = {}
}
