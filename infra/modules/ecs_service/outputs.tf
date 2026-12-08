output "cluster_name" {
  value = aws_ecs_cluster.this.name
}

output "service_name" {
  value = aws_ecs_service.api.name
}

output "cloud_map_service_arn" {
  description = "Integration target for the HTTP API's VPC link."
  value       = aws_service_discovery_service.api.arn
}

output "log_group_name" {
  value = aws_cloudwatch_log_group.api.name
}
