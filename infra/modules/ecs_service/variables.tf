variable "name" {
  description = "Name prefix for every resource."
  type        = string
}

variable "vpc_id" {
  type = string
}

variable "subnet_ids" {
  description = "Public subnets for the task."
  type        = list(string)
}

variable "task_security_group_id" {
  type = string
}

variable "repository_url" {
  description = "ECR repository URL, without a tag."
  type        = string
}

variable "repository_arn" {
  type = string
}

variable "image_tag" {
  description = "Image tag to run (a git SHA)."
  type        = string
}

variable "secret_parameter_arns" {
  description = "Environment variable name => SSM parameter ARN, injected by ECS at task start."
  type        = map(string)
  default     = {}
}

variable "namespace_name" {
  description = "Cloud Map private DNS namespace."
  type        = string
}

variable "app_port" {
  type    = number
  default = 8080
}

variable "cpu" {
  description = "Task CPU units (256 = 0.25 vCPU)."
  type        = number
  default     = 256
}

variable "memory" {
  description = "Task memory in MiB."
  type        = number
  default     = 1024
}

variable "log_retention_days" {
  type    = number
  default = 14
}
