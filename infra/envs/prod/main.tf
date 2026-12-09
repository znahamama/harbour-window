data "aws_caller_identity" "current" {}

locals {
  name       = "harbour-window"
  account_id = data.aws_caller_identity.current.account_id

  # Hand-made SSM parameters (us-east-2), referenced by name only.
  ssm_parameter_arn = { for key, path in var.ssm_parameter_names :
    key => "arn:aws:ssm:us-east-2:${local.account_id}:parameter${path}"
  }
}

module "network" {
  source = "../../modules/network"
  name   = local.name
}

module "ecr" {
  source = "../../modules/ecr"
  name   = "${local.name}-api"
}

module "ecs_service" {
  source = "../../modules/ecs_service"

  name                   = local.name
  vpc_id                 = module.network.vpc_id
  subnet_ids             = module.network.public_subnet_ids
  task_security_group_id = module.network.task_security_group_id
  repository_url         = module.ecr.repository_url
  repository_arn         = module.ecr.repository_arn
  image_tag              = var.image_tag
  namespace_name         = "${local.name}.internal"

  # The app role's connection string (least privilege) for the ingestion worker and warm-up,
  # and the origin secret. The owner string (migrations) is never given to the task.
  secret_parameter_arns = {
    "ConnectionStrings__Default" = local.ssm_parameter_arn["db_app"]
    "OriginVerify__Secret"       = local.ssm_parameter_arn["origin_verify"]
  }
}

module "http_api" {
  source = "../../modules/http_api"

  name                       = local.name
  subnet_ids                 = module.network.public_subnet_ids
  vpc_link_security_group_id = module.network.vpc_link_security_group_id
  cloud_map_service_arn      = module.ecs_service.cloud_map_service_arn
}

module "static_site" {
  source = "../../modules/static_site"
  providers = {
    aws           = aws
    aws.us_east_1 = aws.us_east_1
  }

  name            = local.name
  api_domain_name = module.http_api.api_domain_name
}

module "observability" {
  source = "../../modules/observability"

  name               = local.name
  alarm_email        = var.alarm_email
  api_log_group_name = module.ecs_service.log_group_name
  cluster_name       = module.ecs_service.cluster_name
  service_name       = module.ecs_service.service_name
}
