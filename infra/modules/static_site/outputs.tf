output "distribution_id" {
  value = aws_cloudfront_distribution.this.id
}

output "distribution_domain_name" {
  value = aws_cloudfront_distribution.this.domain_name
}

output "api_origin_id" {
  description = "Origin whose X-Origin-Verify header the sync script sets."
  value       = local.api_origin_id
}

output "site_bucket" {
  value = aws_s3_bucket.site.bucket
}

output "web_acl_arn" {
  value = aws_wafv2_web_acl.this.arn
}
