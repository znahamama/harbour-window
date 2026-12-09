variable "image_tag" {
  description = "API image tag in ECR (a git SHA)."
  type        = string
}

variable "ssm_parameter_names" {
  description = "Hand-made SSM parameters in us-east-2. Terraform uses only their names."
  type        = map(string)
  default = {
    db_owner      = "/harbour-window/db/owner"
    db_app        = "/harbour-window/db/app"
    origin_verify = "/harbour-window/origin-verify"
  }

  validation {
    condition     = alltrue([for path in values(var.ssm_parameter_names) : startswith(path, "/harbour-window/")])
    error_message = "Harbour Window parameters must live under /harbour-window/."
  }
}

variable "alarm_email" {
  description = "Alarm email address: the same one the budgets notify. Pass it as TF_VAR_alarm_email; never commit it."
  type        = string
  sensitive   = true
}
