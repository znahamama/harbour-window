data "aws_caller_identity" "current" {}

locals {
  account_id   = data.aws_caller_identity.current.account_id
  region       = "us-east-2"
  state_bucket = "harbour-window-tfstate-${local.account_id}"
}

# ---------------------------------------------------------------------------
# Terraform state bucket (S3-native locking via use_lockfile; no DynamoDB table)
# ---------------------------------------------------------------------------

resource "aws_s3_bucket" "state" {
  bucket = local.state_bucket

  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_s3_bucket_ownership_controls" "state" {
  bucket = aws_s3_bucket.state.id
  rule {
    object_ownership = "BucketOwnerEnforced"
  }
}

resource "aws_s3_bucket_public_access_block" "state" {
  bucket                  = aws_s3_bucket.state.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_versioning" "state" {
  bucket = aws_s3_bucket.state.id
  versioning_configuration {
    status = "Enabled"
  }
}

resource "aws_s3_bucket_server_side_encryption_configuration" "state" {
  bucket = aws_s3_bucket.state.id
  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

resource "aws_s3_bucket_lifecycle_configuration" "state" {
  bucket = aws_s3_bucket.state.id

  rule {
    id     = "expire-old-state-versions"
    status = "Enabled"
    filter {}
    noncurrent_version_expiration {
      noncurrent_days           = 90
      newer_noncurrent_versions = 20
    }
  }
}

resource "aws_s3_bucket_policy" "state" {
  bucket = aws_s3_bucket.state.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid       = "DenyInsecureTransport"
      Effect    = "Deny"
      Principal = "*"
      Action    = "s3:*"
      Resource  = [aws_s3_bucket.state.arn, "${aws_s3_bucket.state.arn}/*"]
      Condition = { Bool = { "aws:SecureTransport" = "false" } }
    }]
  })
}

# ---------------------------------------------------------------------------
# GitHub Actions OIDC
# The account already has the token.actions.githubusercontent.com provider (another project
# created it, and there can be only one per URL), so it is read here, never managed.
# ---------------------------------------------------------------------------

data "aws_iam_openid_connect_provider" "github" {
  url = "https://token.actions.githubusercontent.com"
}

data "aws_iam_policy_document" "plan_trust" {
  statement {
    actions = ["sts:AssumeRoleWithWebIdentity"]
    principals {
      type        = "Federated"
      identifiers = [data.aws_iam_openid_connect_provider.github.arn]
    }
    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:aud"
      values   = ["sts.amazonaws.com"]
    }
    # Any branch or pull request of this repository (read-only role).
    condition {
      test     = "StringLike"
      variable = "token.actions.githubusercontent.com:sub"
      values   = ["${var.github_oidc_subject_prefix}:*"]
    }
  }
}

data "aws_iam_policy_document" "deploy_trust" {
  statement {
    actions = ["sts:AssumeRoleWithWebIdentity"]
    principals {
      type        = "Federated"
      identifiers = [data.aws_iam_openid_connect_provider.github.arn]
    }
    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:aud"
      values   = ["sts.amazonaws.com"]
    }
    # Only main, or a job running in the protected `prod` environment.
    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:sub"
      values = [
        "${var.github_oidc_subject_prefix}:ref:refs/heads/main",
        "${var.github_oidc_subject_prefix}:environment:prod",
      ]
    }
  }
}

resource "aws_iam_role" "plan" {
  name                 = "harbour-window-github-plan"
  description          = "GitHub Actions, any branch: terraform plan (read-only, Harbour Window resources)."
  assume_role_policy   = data.aws_iam_policy_document.plan_trust.json
  max_session_duration = 3600
}

resource "aws_iam_role" "deploy" {
  name                 = "harbour-window-github-deploy"
  description          = "GitHub Actions, main or prod environment: terraform apply and deploys (Harbour Window resources)."
  assume_role_policy   = data.aws_iam_policy_document.deploy_trust.json
  max_session_duration = 3600
}

resource "aws_iam_policy" "read" {
  name        = "harbour-window-read"
  description = "Read Harbour Window infrastructure for terraform plan. Never reads parameter values or other projects' data."
  policy      = data.aws_iam_policy_document.read.json
}

resource "aws_iam_policy" "state_plan" {
  name        = "harbour-window-state-plan"
  description = "Read Terraform state, take the S3 lock file, never read secret values."
  policy      = data.aws_iam_policy_document.state_plan.json
}

resource "aws_iam_policy" "state_deploy" {
  name        = "harbour-window-state-deploy"
  description = "Read and write Terraform state."
  policy      = data.aws_iam_policy_document.state_deploy.json
}

resource "aws_iam_policy" "deploy_core" {
  name        = "harbour-window-deploy-core"
  description = "Create and change Harbour Window IAM, ECR, ECS, logs, S3 site, SSM read for migrations."
  policy      = data.aws_iam_policy_document.deploy_core.json
}

resource "aws_iam_policy" "deploy_network_edge" {
  name        = "harbour-window-deploy-network-edge"
  description = "Create and change Harbour Window VPC, API Gateway, Cloud Map, CloudFront."
  policy      = data.aws_iam_policy_document.deploy_network_edge.json
}

resource "aws_iam_role_policy_attachment" "plan" {
  for_each = {
    read  = aws_iam_policy.read.arn
    state = aws_iam_policy.state_plan.arn
  }
  role       = aws_iam_role.plan.name
  policy_arn = each.value
}

resource "aws_iam_role_policy_attachment" "deploy" {
  for_each = {
    read         = aws_iam_policy.read.arn
    state        = aws_iam_policy.state_deploy.arn
    core         = aws_iam_policy.deploy_core.arn
    network_edge = aws_iam_policy.deploy_network_edge.arn
  }
  role       = aws_iam_role.deploy.name
  policy_arn = each.value
}

# ---------------------------------------------------------------------------
# AWS Budgets
# The account holds other projects, so these budgets count only costs tagged
# Project=harbour-window. The `Project` cost allocation tag must be activated once in
# Billing → Cost allocation tags, or these budgets will show $0.
# ---------------------------------------------------------------------------

resource "aws_budgets_budget" "monthly" {
  for_each = { for limit in var.budget_limits_usd : tostring(limit) => limit }

  name         = "harbour-window-monthly-${each.key}usd"
  budget_type  = "COST"
  limit_amount = format("%.2f", each.value)
  limit_unit   = "USD"
  time_unit    = "MONTHLY"

  cost_filter {
    name   = "TagKeyValue"
    values = ["user:Project$harbour-window"]
  }

  notification {
    comparison_operator        = "GREATER_THAN"
    threshold                  = 100
    threshold_type             = "PERCENTAGE"
    notification_type          = "ACTUAL"
    subscriber_email_addresses = var.budget_notification_emails
  }

  notification {
    comparison_operator        = "GREATER_THAN"
    threshold                  = 100
    threshold_type             = "PERCENTAGE"
    notification_type          = "FORECASTED"
    subscriber_email_addresses = var.budget_notification_emails
  }
}
