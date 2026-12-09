terraform {
  required_version = ">= 1.11.0"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.75"
    }
  }

  # Partial configuration: the bucket name contains the account id, so pass it at init:
  #   terraform init -backend-config="bucket=harbour-window-tfstate-<account-id>"
  backend "s3" {
    key          = "envs/prod/terraform.tfstate"
    region       = "us-east-2"
    encrypt      = true
    use_lockfile = true
  }
}

locals {
  default_tags = {
    Project     = "harbour-window"
    ManagedBy   = "terraform"
    Environment = "prod"
  }
}

provider "aws" {
  region = "us-east-2"

  default_tags {
    tags = local.default_tags
  }
}

# CloudFront-scoped resources only (the ACM certificate for a custom domain, decision 4).
provider "aws" {
  alias  = "us_east_1"
  region = "us-east-1"

  default_tags {
    tags = local.default_tags
  }
}
