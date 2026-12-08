output "api_endpoint" {
  description = "https://{id}.execute-api.us-east-2.amazonaws.com"
  value       = aws_apigatewayv2_api.this.api_endpoint
}

output "api_domain_name" {
  description = "Host name for the CloudFront origin."
  value       = replace(aws_apigatewayv2_api.this.api_endpoint, "https://", "")
}
