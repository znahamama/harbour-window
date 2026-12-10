variable "github_oidc_subject_prefix" {
  description = <<-EOT
    The start of the GitHub OIDC token's sub claim for this repository. The repository uses GitHub's
    immutable subject (actions/oidc/customization/sub: use_immutable_subject = true), which names the
    owner and repository by name and id, so a deleted and re-created repository, or a new owner of
    the name, cannot assume the roles. Check with:
      gh api repos/<owner>/<repo>/actions/oidc/customization/sub --jq .sub_claim_prefix
  EOT
  type        = string
  default     = "repo:znahamama@113527488/harbour-window@1487900504"

  validation {
    condition     = can(regex("^repo:[^/@]+@[0-9]+/[^/@]+@[0-9]+$", var.github_oidc_subject_prefix))
    error_message = "Use the immutable form repo:<owner>@<owner-id>/<repo>@<repo-id>."
  }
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
