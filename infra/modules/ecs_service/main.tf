data "aws_region" "current" {}

locals {
  container_name = "api"
  image          = "${var.repository_url}:${var.image_tag}"

  # Hand-made SSM parameters, referenced by ARN only; Terraform never reads their values.
  secrets = { for env_name, parameter_arn in var.secret_parameter_arns : env_name => parameter_arn }
}

# ---------------------------------------------------------------------------
# Cluster and logs
# ---------------------------------------------------------------------------

resource "aws_ecs_cluster" "this" {
  name = var.name

  setting {
    name  = "containerInsights"
    value = "disabled" # cost: see the plan's "Things that could surprise you"
  }
}

resource "aws_cloudwatch_log_group" "api" {
  name              = "/${var.name}/api"
  retention_in_days = var.log_retention_days
}

# ---------------------------------------------------------------------------
# Cloud Map: API Gateway's VPC link finds the task through these SRV records.
# ---------------------------------------------------------------------------

resource "aws_service_discovery_private_dns_namespace" "this" {
  name        = var.namespace_name
  description = "Harbour Window private service discovery"
  vpc         = var.vpc_id
}

resource "aws_service_discovery_service" "api" {
  name = "api"

  dns_config {
    namespace_id   = aws_service_discovery_private_dns_namespace.this.id
    routing_policy = "MULTIVALUE"

    dns_records {
      type = "SRV" # API Gateway private integrations need SRV records
      ttl  = 10
    }
  }

  # Lets ECS report the container health check result to Cloud Map, so a task is discoverable
  # only once it is healthy. The provider marks this block deprecated, and AWS always uses 1 for
  # failure_threshold, but provider 6.75 drops an empty block and creates the service without
  # it (week-1 spike, check 4), so the value is set explicitly.
  health_check_custom_config {
    failure_threshold = 1
  }

  force_destroy = true
}

# ---------------------------------------------------------------------------
# IAM
# ---------------------------------------------------------------------------

data "aws_iam_policy_document" "ecs_tasks_trust" {
  statement {
    actions = ["sts:AssumeRole"]
    principals {
      type        = "Service"
      identifiers = ["ecs-tasks.amazonaws.com"]
    }
  }
}

# Used by the ECS agent: pull the image, write logs, inject the SSM secrets.
resource "aws_iam_role" "execution" {
  name               = "${var.name}-api-execution"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_trust.json
}

data "aws_iam_policy_document" "execution" {
  statement {
    sid       = "EcrLogin"
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    sid       = "PullApiImage"
    actions   = ["ecr:BatchCheckLayerAvailability", "ecr:BatchGetImage", "ecr:GetDownloadUrlForLayer"]
    resources = [var.repository_arn]
  }

  statement {
    sid       = "WriteApiLogs"
    actions   = ["logs:CreateLogStream", "logs:PutLogEvents"]
    resources = ["${aws_cloudwatch_log_group.api.arn}:*"]
  }

  # Only the parameters this task is given (never /harbour-window/db/owner), each by exact ARN.
  dynamic "statement" {
    for_each = length(local.secrets) > 0 ? [1] : []
    content {
      sid       = "ReadTaskSecrets"
      actions   = ["ssm:GetParameters"]
      resources = values(local.secrets)
    }
  }

  # Decryption of those same parameters only: SSM sets the parameter's ARN as the encryption
  # context. They use the AWS managed key alias/aws/ssm, whose own key policy already allows
  # decryption through SSM to the whole account, so this statement documents the exact grant
  # rather than narrowing it; the ssm:GetParameters statement above is the effective limit.
  dynamic "statement" {
    for_each = length(local.secrets) > 0 ? [1] : []
    content {
      sid       = "DecryptTaskSecrets"
      actions   = ["kms:Decrypt"]
      resources = [data.aws_kms_alias.ssm.target_key_arn]

      condition {
        test     = "StringEquals"
        variable = "kms:ViaService"
        values   = ["ssm.${data.aws_region.current.region}.amazonaws.com"]
      }

      condition {
        test     = "StringEquals"
        variable = "kms:EncryptionContext:PARAMETER_ARN"
        values   = values(local.secrets)
      }
    }
  }
}

data "aws_kms_alias" "ssm" {
  name = "alias/aws/ssm"
}

resource "aws_iam_role_policy" "execution" {
  name   = "${var.name}-api-execution"
  role   = aws_iam_role.execution.id
  policy = data.aws_iam_policy_document.execution.json
}

# Used by the application itself. No permissions yet.
resource "aws_iam_role" "task" {
  name               = "${var.name}-api-task"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_trust.json
}

# ---------------------------------------------------------------------------
# Task definition and service
# ---------------------------------------------------------------------------

resource "aws_ecs_task_definition" "api" {
  family                   = "${var.name}-api"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = var.cpu
  memory                   = var.memory
  execution_role_arn       = aws_iam_role.execution.arn
  task_role_arn            = aws_iam_role.task.arn

  runtime_platform {
    operating_system_family = "LINUX"
    cpu_architecture        = "ARM64"
  }

  container_definitions = jsonencode([{
    name      = local.container_name
    image     = local.image
    essential = true

    portMappings = [{
      name          = "http"
      containerPort = var.app_port
      protocol      = "tcp"
    }]

    environment = [
      { name = "ASPNETCORE_ENVIRONMENT", value = "Production" },
      { name = "ASPNETCORE_HTTP_PORTS", value = tostring(var.app_port) },
    ]

    secrets = [for env_name, parameter_arn in local.secrets : { name = env_name, valueFrom = parameter_arn }]

    # The runtime image has no curl; the app checks itself (exit 0 = healthy).
    healthCheck = {
      command     = ["CMD", "dotnet", "HarbourWindow.Api.dll", "--healthcheck"]
      interval    = 30
      timeout     = 5
      retries     = 3
      startPeriod = 30
    }

    # Give an in-flight ingestion write time to finish before SIGKILL.
    stopTimeout = 120

    logConfiguration = {
      logDriver = "awslogs"
      options = {
        "awslogs-group"         = aws_cloudwatch_log_group.api.name
        "awslogs-region"        = data.aws_region.current.region
        "awslogs-stream-prefix" = local.container_name
      }
    }
  }])
}

resource "aws_ecs_service" "api" {
  name             = "${var.name}-api"
  cluster          = aws_ecs_cluster.this.id
  task_definition  = aws_ecs_task_definition.api.arn
  desired_count    = 1
  launch_type      = "FARGATE"
  platform_version = "LATEST"

  # Rolling update: start the new task, wait for it to be healthy, then stop the old one.
  deployment_minimum_healthy_percent = 100
  deployment_maximum_percent         = 200

  deployment_circuit_breaker {
    enable   = true
    rollback = true
  }

  network_configuration {
    subnets          = var.subnet_ids
    security_groups  = [var.task_security_group_id]
    assign_public_ip = true # outbound internet without a NAT gateway
  }

  service_registries {
    registry_arn   = aws_service_discovery_service.api.arn
    container_name = local.container_name
    container_port = var.app_port
  }

  enable_ecs_managed_tags = true
  propagate_tags          = "SERVICE"
  wait_for_steady_state   = true
}
