variable "name" {
  description = "Name prefix (harbour-window)."
  type        = string
}

variable "alarm_email" {
  description = "Where alarm emails go: the budget alert address. Kept out of the repository and plan output."
  type        = string
  sensitive   = true
}

variable "api_log_group_name" {
  description = "The API task's log group, where the worker logs IngestionSucceeded (EventId 2001)."
  type        = string
}

variable "cluster_name" {
  type = string
}

variable "service_name" {
  type = string
}

variable "source_codes" {
  description = "Sources that get a failure alarm: short name for the alarm => the source's code in the database and logs."
  type        = map(string)
  default = {
    erddap = "smartatlantic-erddap"
    eccc   = "eccc-swob"
  }
}
