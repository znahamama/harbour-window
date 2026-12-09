variable "name" {
  description = "Name prefix for every resource."
  type        = string
}

variable "subnet_ids" {
  description = "Subnets for the VPC link's network interfaces."
  type        = list(string)
}

variable "vpc_link_security_group_id" {
  type = string
}

variable "cloud_map_service_arn" {
  description = "Cloud Map service (SRV records) the VPC link integration targets."
  type        = string
}

variable "throttling_burst_limit" {
  description = "Burst size across the whole stage (ADR 0002)."
  type        = number
  default     = 20
}

variable "throttling_rate_limit" {
  description = "Requests per second across the whole stage. With no WAF this caps the API Gateway bill (ADR 0002)."
  type        = number
  default     = 5
}

variable "log_retention_days" {
  type    = number
  default = 14
}
