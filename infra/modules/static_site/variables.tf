variable "name" {
  description = "Name prefix for every resource."
  type        = string
}

variable "api_domain_name" {
  description = "API Gateway host name ({id}.execute-api.us-east-2.amazonaws.com)."
  type        = string
}

variable "api_cache_policy_name" {
  description = <<-EOT
    AWS managed cache policy for /v1/*. The plan's choice honours the API's Cache-Control headers
    and keys on query strings. It also puts the Host header in the cache key, and CloudFront
    forwards cache-key headers to the origin, which API Gateway may reject; the spike checks
    this (fallback: Managed-CachingDisabled).
  EOT
  type        = string
  default     = "UseOriginCacheControlHeaders-QueryStrings"
}

variable "rate_limit_per_5_minutes" {
  description = "WAF rate-based rule: requests per IP per 5 minutes before a 429."
  type        = number
  default     = 500
}

variable "flat_rate_plan_tier" {
  description = "CloudFront flat-rate plan tier (FREE, PRO, ...). null = pay-as-you-go, no subscription."
  type        = string
  default     = "FREE"
}
