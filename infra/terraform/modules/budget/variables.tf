variable "name" {
  type = string
}

variable "subscription_id" {
  type = string
}

variable "amount" {
  type        = number
  description = "Monthly amount in the subscription's currency."
}

variable "start_date" {
  type        = string
  default     = "2026-12-01T00:00:00Z"
  description = "The first day of a month."
}

variable "actual_thresholds" {
  type    = list(number)
  default = [50, 80, 100]
}

variable "forecast_threshold" {
  type    = number
  default = 100
}

variable "contact_emails" {
  type        = list(string)
  description = "Who gets the alerts. Never committed: pass them as a variable at run time."
}
