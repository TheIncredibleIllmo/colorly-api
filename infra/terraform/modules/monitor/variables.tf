variable "name" {
  type        = string
  description = "Prefix for the resource names, for example colorly-dev."
}

variable "location" {
  type = string
}

variable "resource_group_name" {
  type = string
}

variable "retention_days" {
  type    = number
  default = 30
}

variable "daily_quota_gb" {
  type        = number
  default     = 0.1
  description = "Cap on log ingestion per day, in GB. -1 removes the cap."
}

variable "tags" {
  type    = map(string)
  default = {}
}
