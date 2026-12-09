variable "name" {
  description = "Name prefix for every resource."
  type        = string
}

variable "api_domain_name" {
  description = "API Gateway host name ({id}.execute-api.us-east-2.amazonaws.com)."
  type        = string
}
