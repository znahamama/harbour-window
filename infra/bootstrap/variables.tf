variable "github_repository" {
  description = "GitHub repository allowed to assume the CI roles, as owner/name."
  type        = string
  default     = "znahamama/harbour-window"
}

variable "budget_notification_emails" {
  description = "Addresses that receive the AWS Budgets alerts. Pass on the command line; not committed."
  type        = list(string)

  validation {
    condition     = length(var.budget_notification_emails) > 0
    error_message = "Give at least one address for the budget alerts."
  }
}

variable "budget_limits_usd" {
  description = "Monthly budgets, in USD. The plan sets alerts at $15 and $25."
  type        = list(number)
  default     = [15, 25]
}
