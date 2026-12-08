variable "name" {
  description = "Name prefix for every resource."
  type        = string
}

variable "cidr_block" {
  description = "VPC CIDR. Subnets are /24s carved from it."
  type        = string
  default     = "10.40.0.0/16"
}

variable "subnet_count" {
  description = "Public subnets, one per availability zone. The VPC link uses all of them."
  type        = number
  default     = 2
}

variable "app_port" {
  description = "Port the API container listens on."
  type        = number
  default     = 8080
}
