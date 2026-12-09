# API Gateway HTTP API → VPC link → Cloud Map → the Fargate task. Replaces an ALB.
# Hard limits that shape later phases: 30-second integration timeout, no WebSockets.

resource "aws_apigatewayv2_api" "this" {
  name          = var.name
  protocol_type = "HTTP"
  description   = "Harbour Window /v1. Reached through CloudFront; the API rejects requests without the origin-verify header."
}

resource "aws_apigatewayv2_vpc_link" "this" {
  name               = var.name
  subnet_ids         = var.subnet_ids
  security_group_ids = [var.vpc_link_security_group_id]
}

resource "aws_apigatewayv2_integration" "api" {
  api_id             = aws_apigatewayv2_api.this.id
  integration_type   = "HTTP_PROXY"
  integration_method = "ANY"
  connection_type    = "VPC_LINK"
  connection_id      = aws_apigatewayv2_vpc_link.this.id
  integration_uri    = var.cloud_map_service_arn

  payload_format_version = "1.0"
  timeout_milliseconds   = 30000
}

# /v1/* is the API. /docs (Scalar's page and its three assets under /docs/) and /openapi/v1.json are
# its public documentation. /health stays internal: only the container health check calls it.
resource "aws_apigatewayv2_route" "v1" {
  api_id    = aws_apigatewayv2_api.this.id
  route_key = "ANY /v1/{proxy+}"
  target    = "integrations/${aws_apigatewayv2_integration.api.id}"
}

resource "aws_apigatewayv2_route" "docs" {
  for_each = toset(["GET /docs", "GET /docs/{proxy+}", "GET /openapi/{proxy+}"])

  api_id    = aws_apigatewayv2_api.this.id
  route_key = each.value
  target    = "integrations/${aws_apigatewayv2_integration.api.id}"
}

resource "aws_cloudwatch_log_group" "access" {
  name              = "/${var.name}/http-api-access"
  retention_in_days = var.log_retention_days
}

resource "aws_apigatewayv2_stage" "default" {
  api_id      = aws_apigatewayv2_api.this.id
  name        = "$default"
  auto_deploy = true

  # Backstop on the bill; the WAF rate rule at CloudFront is the real per-IP limit.
  default_route_settings {
    throttling_burst_limit = var.throttling_burst_limit
    throttling_rate_limit  = var.throttling_rate_limit
  }

  access_log_settings {
    destination_arn = aws_cloudwatch_log_group.access.arn
    format = jsonencode({
      requestId          = "$context.requestId"
      requestTime        = "$context.requestTime"
      httpMethod         = "$context.httpMethod"
      path               = "$context.path"
      status             = "$context.status"
      responseLength     = "$context.responseLength"
      integrationStatus  = "$context.integrationStatus"
      integrationError   = "$context.integrationErrorMessage"
      integrationLatency = "$context.integrationLatency"
      sourceIp           = "$context.identity.sourceIp"
    })
  }
}
