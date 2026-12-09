output "site_url" {
  value = "https://${module.static_site.distribution_domain_name}"
}

output "distribution_id" {
  value = module.static_site.distribution_id
}

output "api_origin_id" {
  value = module.static_site.api_origin_id
}

output "execute_api_endpoint" {
  description = "Direct API Gateway URL. Requests here must get 403 (no origin-verify header)."
  value       = module.http_api.api_endpoint
}

output "ecr_repository_url" {
  value = module.ecr.repository_url
}

output "ecs_cluster_name" {
  value = module.ecs_service.cluster_name
}

output "ecs_service_name" {
  value = module.ecs_service.service_name
}

output "api_log_group" {
  value = module.ecs_service.log_group_name
}

output "site_bucket" {
  value = module.static_site.site_bucket
}

output "alarm_topic_arn" {
  value = module.observability.alarm_topic_arn
}

output "alarm_names" {
  value = module.observability.alarm_names
}
