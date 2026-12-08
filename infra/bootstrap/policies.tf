# IAM policies for the GitHub Actions roles.
#
# This AWS account holds other projects, so every write is limited to Harbour Window
# resources: by name (harbour-window-*, /harbour-window/*) where the service supports
# resource-level permissions, and by the Project=harbour-window tag where it supports
# tag conditions. A few services (Cloud Map, Route 53 private zones created by Cloud Map,
# API Gateway) offer neither in a usable form; those are noted inline.
#
# These policies are first exercised by CI in build-order task 11. The week-1 spike is
# applied by hand with your own credentials.

locals {
  arn_prefix = "arn:aws"
  name       = "harbour-window"

  project_tag = { "aws:ResourceTag/Project" = local.name }
  request_tag = { "aws:RequestTag/Project" = local.name }

  # The CI roles themselves, which only bootstrap (applied by hand) may change.
  ci_role_arns = [
    "${local.arn_prefix}:iam::${local.account_id}:role/${local.name}-github-*",
  ]
}

# ---------------------------------------------------------------------------
# Read: terraform plan. Describe/List calls mostly cannot be scoped by resource, but
# nothing here returns secret values or other projects' data (no ssm:GetParameter*,
# no secretsmanager, no lambda, no s3:GetObject outside the state bucket). The plan role also
# gets an explicit deny on reading parameter and secret values (see state_plan).
# ---------------------------------------------------------------------------

data "aws_iam_policy_document" "read" {
  statement {
    sid = "DescribeAndList"
    actions = [
      "acm:DescribeCertificate",
      "acm:ListCertificates",
      "acm:ListTagsForCertificate",
      "apigateway:GET",
      "application-autoscaling:Describe*",
      "cloudfront:Describe*",
      "cloudfront:Get*",
      "cloudfront:List*",
      "cloudwatch:Describe*",
      "cloudwatch:ListTagsForResource",
      "ec2:Describe*",
      "ecr:DescribeImages",
      "ecr:DescribeRepositories",
      "ecr:GetLifecyclePolicy",
      "ecr:GetRepositoryPolicy",
      "ecr:ListImages",
      "ecr:ListTagsForResource",
      "ecs:Describe*",
      "ecs:List*",
      "iam:GetOpenIDConnectProvider",
      "iam:ListOpenIDConnectProviders",
      "logs:Describe*",
      "logs:GetLogDelivery",
      "logs:ListLogDeliveries",
      "logs:ListTagsForResource",
      "logs:ListTagsLogGroup",
      "pricingplanmanager:Get*",
      "pricingplanmanager:List*",
      "route53:GetHostedZone",
      "route53:ListHostedZones*",
      "route53:ListResourceRecordSets",
      "route53:ListTagsForResource",
      "servicediscovery:Get*",
      "servicediscovery:List*",
      "ssm:DescribeParameters",
      "wafv2:Get*",
      "wafv2:List*",
    ]
    resources = ["*"]
  }

  statement {
    sid = "IamReadOwnRolesAndPolicies"
    actions = [
      "iam:GetPolicy",
      "iam:GetPolicyVersion",
      "iam:GetRole",
      "iam:GetRolePolicy",
      "iam:ListAttachedRolePolicies",
      "iam:ListInstanceProfilesForRole",
      "iam:ListPolicyVersions",
      "iam:ListRolePolicies",
      "iam:ListRoleTags",
      "iam:ListPolicyTags",
    ]
    resources = [
      "${local.arn_prefix}:iam::${local.account_id}:role/${local.name}-*",
      "${local.arn_prefix}:iam::${local.account_id}:policy/${local.name}-*",
      "${local.arn_prefix}:iam::aws:policy/*",
    ]
  }

  statement {
    sid       = "S3ReadOwnBucketConfig"
    actions   = ["s3:GetBucket*", "s3:GetEncryptionConfiguration", "s3:GetLifecycleConfiguration", "s3:GetAccelerateConfiguration", "s3:GetReplicationConfiguration", "s3:GetIntelligentTieringConfiguration", "s3:ListBucket"]
    resources = ["${local.arn_prefix}:s3:::${local.name}-*"]
  }

  statement {
    sid       = "SsmTagsOfOwnParameters"
    actions   = ["ssm:ListTagsForResource"]
    resources = ["${local.arn_prefix}:ssm:${local.region}:${local.account_id}:parameter/${local.name}/*"]
  }

  statement {
    sid       = "BudgetsReadOwn"
    actions   = ["budgets:ViewBudget", "budgets:ListTagsForResource"]
    resources = ["${local.arn_prefix}:budgets::${local.account_id}:budget/${local.name}-*"]
  }
}

# ---------------------------------------------------------------------------
# State
# ---------------------------------------------------------------------------

data "aws_iam_policy_document" "state_plan" {
  # Plan role only (the deploy role reads /harbour-window/db/owner for migrations).
  statement {
    sid       = "NeverReadSecretValues"
    effect    = "Deny"
    actions   = ["ssm:GetParameter*", "secretsmanager:GetSecretValue", "kms:Decrypt"]
    resources = ["*"]
  }

  statement {
    sid       = "ListStateBucket"
    actions   = ["s3:ListBucket"]
    resources = [aws_s3_bucket.state.arn]
  }
  statement {
    sid       = "ReadState"
    actions   = ["s3:GetObject"]
    resources = ["${aws_s3_bucket.state.arn}/*"]
  }
  statement {
    sid       = "TakeLock"
    actions   = ["s3:PutObject", "s3:DeleteObject"]
    resources = ["${aws_s3_bucket.state.arn}/*.tflock"]
  }
}

data "aws_iam_policy_document" "state_deploy" {
  statement {
    sid       = "ListStateBucket"
    actions   = ["s3:ListBucket"]
    resources = [aws_s3_bucket.state.arn]
  }
  # Only the prod environment's state; bootstrap's state is changed by hand only.
  statement {
    sid       = "ReadWriteProdState"
    actions   = ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"]
    resources = ["${aws_s3_bucket.state.arn}/envs/*"]
  }
}

# ---------------------------------------------------------------------------
# Deploy, part 1: IAM, ECR, ECS, logs, the site bucket, alarms, the migration secret.
# ---------------------------------------------------------------------------

data "aws_iam_policy_document" "deploy_core" {
  statement {
    sid = "IamManageOwnRolesAndPolicies"
    actions = [
      "iam:AttachRolePolicy", "iam:CreatePolicy", "iam:CreatePolicyVersion", "iam:CreateRole",
      "iam:DeletePolicy", "iam:DeletePolicyVersion", "iam:DeleteRole", "iam:DeleteRolePolicy",
      "iam:DetachRolePolicy", "iam:PutRolePolicy", "iam:TagPolicy", "iam:TagRole",
      "iam:UntagPolicy", "iam:UntagRole", "iam:UpdateAssumeRolePolicy", "iam:UpdateRole",
      "iam:UpdateRoleDescription",
    ]
    resources = [
      "${local.arn_prefix}:iam::${local.account_id}:role/${local.name}-*",
      "${local.arn_prefix}:iam::${local.account_id}:policy/${local.name}-*",
    ]
  }

  statement {
    sid         = "IamNeverChangeTheCiRoles"
    effect      = "Deny"
    not_actions = ["iam:Get*", "iam:List*"]
    resources   = local.ci_role_arns
  }

  statement {
    sid       = "PassOwnRolesToEcsOnly"
    actions   = ["iam:PassRole"]
    resources = ["${local.arn_prefix}:iam::${local.account_id}:role/${local.name}-*"]
    condition {
      test     = "StringEquals"
      variable = "iam:PassedToService"
      values   = ["ecs-tasks.amazonaws.com"]
    }
  }

  statement {
    sid       = "ServiceLinkedRoles"
    actions   = ["iam:CreateServiceLinkedRole"]
    resources = ["*"]
    condition {
      test     = "StringEquals"
      variable = "iam:AWSServiceName"
      values   = ["ecs.amazonaws.com", "ops.apigateway.amazonaws.com", "servicediscovery.amazonaws.com"]
    }
  }

  statement {
    sid       = "EcrOwnRepositories"
    actions   = ["ecr:*"]
    resources = ["${local.arn_prefix}:ecr:${local.region}:${local.account_id}:repository/${local.name}-*"]
  }

  statement {
    sid       = "EcrLogin"
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    sid = "EcsOwnClusterAndServices"
    actions = [
      "ecs:CreateCluster", "ecs:DeleteCluster", "ecs:PutClusterCapacityProviders", "ecs:UpdateCluster",
      "ecs:UpdateClusterSettings", "ecs:CreateService", "ecs:DeleteService", "ecs:UpdateService",
      "ecs:TagResource", "ecs:UntagResource",
    ]
    resources = [
      "${local.arn_prefix}:ecs:${local.region}:${local.account_id}:cluster/${local.name}*",
      "${local.arn_prefix}:ecs:${local.region}:${local.account_id}:service/${local.name}*/*",
      "${local.arn_prefix}:ecs:${local.region}:${local.account_id}:task-definition/${local.name}*:*",
    ]
  }

  # RegisterTaskDefinition and DeregisterTaskDefinition do not support resource-level permissions.
  statement {
    sid       = "EcsTaskDefinitions"
    actions   = ["ecs:RegisterTaskDefinition", "ecs:DeregisterTaskDefinition"]
    resources = ["*"]
  }

  statement {
    sid     = "LogsOwnGroups"
    actions = ["logs:*"]
    resources = [
      "${local.arn_prefix}:logs:${local.region}:${local.account_id}:log-group:/${local.name}/*",
      "${local.arn_prefix}:logs:${local.region}:${local.account_id}:log-group:/${local.name}/*:*",
    ]
  }

  # API Gateway HTTP API access logging goes through CloudWatch Logs vended-log delivery,
  # whose calls do not support resource-level permissions.
  statement {
    sid = "LogsDeliveryForApiGateway"
    actions = [
      "logs:CreateLogDelivery", "logs:DeleteLogDelivery", "logs:UpdateLogDelivery",
      "logs:PutResourcePolicy", "logs:DescribeResourcePolicies",
    ]
    resources = ["*"]
  }

  statement {
    sid       = "S3OwnSiteBuckets"
    actions   = ["s3:*"]
    resources = ["${local.arn_prefix}:s3:::${local.name}-site-*", "${local.arn_prefix}:s3:::${local.name}-site-*/*"]
  }

  statement {
    sid       = "AlarmsOwn"
    actions   = ["cloudwatch:PutMetricAlarm", "cloudwatch:DeleteAlarms", "cloudwatch:TagResource", "cloudwatch:UntagResource"]
    resources = ["${local.arn_prefix}:cloudwatch:${local.region}:${local.account_id}:alarm:${local.name}-*"]
  }

  # deploy-api.yml's migration step reads the owner connection string (plan, task 11).
  # The parameter uses the AWS managed key alias/aws/ssm, whose key policy already allows
  # decryption through SSM for principals in this account.
  statement {
    sid       = "ReadOwnerConnectionStringForMigrations"
    actions   = ["ssm:GetParameter"]
    resources = ["${local.arn_prefix}:ssm:${local.region}:${local.account_id}:parameter/${local.name}/db/owner"]
  }
}

# ---------------------------------------------------------------------------
# Deploy, part 2: network, API Gateway, Cloud Map, CloudFront, WAF, flat-rate plan.
# ---------------------------------------------------------------------------

data "aws_iam_policy_document" "deploy_network_edge" {
  # New EC2 network resources must carry Project=harbour-window (default_tags sends it on create).
  statement {
    sid = "Ec2CreateTagged"
    actions = [
      "ec2:CreateVpc", "ec2:CreateSubnet", "ec2:CreateInternetGateway", "ec2:CreateRouteTable",
      "ec2:CreateSecurityGroup",
    ]
    resources = ["*"]
    condition {
      test     = "StringEquals"
      variable = "aws:RequestTag/Project"
      values   = [local.name]
    }
  }

  statement {
    sid       = "Ec2TagOnCreate"
    actions   = ["ec2:CreateTags"]
    resources = ["*"]
    condition {
      test     = "StringEquals"
      variable = "ec2:CreateAction"
      values   = ["CreateVpc", "CreateSubnet", "CreateInternetGateway", "CreateRouteTable", "CreateSecurityGroup"]
    }
  }

  # Changes and deletes only on resources already tagged Project=harbour-window.
  statement {
    sid = "Ec2ManageTagged"
    actions = [
      "ec2:AssociateRouteTable", "ec2:AttachInternetGateway", "ec2:AuthorizeSecurityGroupEgress",
      "ec2:AuthorizeSecurityGroupIngress", "ec2:CreateRoute", "ec2:CreateTags", "ec2:DeleteInternetGateway",
      "ec2:DeleteRoute", "ec2:DeleteRouteTable", "ec2:DeleteSecurityGroup", "ec2:DeleteSubnet",
      "ec2:DeleteTags", "ec2:DeleteVpc", "ec2:DetachInternetGateway", "ec2:DisassociateRouteTable",
      "ec2:ModifySecurityGroupRules", "ec2:ModifySubnetAttribute", "ec2:ModifyVpcAttribute",
      "ec2:ReplaceRoute", "ec2:RevokeSecurityGroupEgress", "ec2:RevokeSecurityGroupIngress",
      "ec2:UpdateSecurityGroupRuleDescriptionsEgress", "ec2:UpdateSecurityGroupRuleDescriptionsIngress",
    ]
    resources = ["*"]
    condition {
      test     = "StringEquals"
      variable = "aws:ResourceTag/Project"
      values   = [local.name]
    }
  }

  # API Gateway v2 resource ARNs carry generated ids, so these are scoped to HTTP APIs and VPC links
  # in this region, not by name.
  statement {
    sid     = "ApiGatewayHttpApis"
    actions = ["apigateway:DELETE", "apigateway:PATCH", "apigateway:POST", "apigateway:PUT", "apigateway:TagResource", "apigateway:UntagResource"]
    resources = [
      "${local.arn_prefix}:apigateway:${local.region}::/apis",
      "${local.arn_prefix}:apigateway:${local.region}::/apis/*",
      "${local.arn_prefix}:apigateway:${local.region}::/vpclinks",
      "${local.arn_prefix}:apigateway:${local.region}::/vpclinks/*",
      "${local.arn_prefix}:apigateway:${local.region}::/tags/*",
    ]
  }

  # Cloud Map has no name-based ARNs; its private DNS namespace creates a Route 53 private hosted
  # zone with the caller's permissions, so those calls cannot be scoped by name either.
  statement {
    sid = "CloudMapAndItsPrivateZone"
    actions = [
      "servicediscovery:CreatePrivateDnsNamespace", "servicediscovery:CreateService",
      "servicediscovery:DeleteNamespace", "servicediscovery:DeleteService", "servicediscovery:TagResource",
      "servicediscovery:UntagResource", "servicediscovery:UpdatePrivateDnsNamespace",
      "servicediscovery:UpdateService", "servicediscovery:RegisterInstance", "servicediscovery:DeregisterInstance",
      "route53:AssociateVPCWithHostedZone", "route53:ChangeResourceRecordSets", "route53:CreateHostedZone",
      "route53:DeleteHostedZone", "route53:DisassociateVPCFromHostedZone", "route53:GetChange",
      "route53:ChangeTagsForResource",
    ]
    resources = ["*"]
  }

  statement {
    sid       = "CloudFrontCreateTagged"
    actions   = ["cloudfront:CreateDistribution", "cloudfront:CreateDistributionWithTags", "cloudfront:TagResource"]
    resources = ["*"]
    condition {
      test     = "StringEquals"
      variable = "aws:RequestTag/Project"
      values   = [local.name]
    }
  }

  statement {
    sid       = "CloudFrontManageTagged"
    actions   = ["cloudfront:UpdateDistribution", "cloudfront:DeleteDistribution", "cloudfront:CreateInvalidation", "cloudfront:UntagResource", "cloudfront:TagResource"]
    resources = ["*"]
    condition {
      test     = "StringEquals"
      variable = "aws:ResourceTag/Project"
      values   = [local.name]
    }
  }

  # Origin access controls cannot be tagged.
  statement {
    sid       = "CloudFrontOriginAccessControl"
    actions   = ["cloudfront:CreateOriginAccessControl", "cloudfront:UpdateOriginAccessControl", "cloudfront:DeleteOriginAccessControl"]
    resources = ["*"]
  }

  statement {
    sid       = "WafOwnWebAcls"
    actions   = ["wafv2:CreateWebACL", "wafv2:UpdateWebACL", "wafv2:DeleteWebACL", "wafv2:TagResource", "wafv2:UntagResource", "wafv2:PutLoggingConfiguration", "wafv2:DeleteLoggingConfiguration"]
    resources = ["${local.arn_prefix}:wafv2:us-east-1:${local.account_id}:global/webacl/${local.name}-*/*"]
  }

  statement {
    sid       = "CloudFrontFlatRatePlan"
    actions   = ["pricingplanmanager:*"]
    resources = ["*"]
  }
}
