terraform {
  required_version = ">= 1.11.0"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.75"
    }
  }

  # First apply runs with local state (the bucket does not exist yet). After it succeeds,
  # uncomment this block and move bootstrap's own state into the bucket it created:
  #   terraform init -migrate-state -backend-config="bucket=harbour-window-tfstate-<account-id>"
  # See infra/README.md.
  #
  # backend "s3" {
  #   key          = "bootstrap/terraform.tfstate"
  #   region       = "us-east-2"
  #   encrypt      = true
  #   use_lockfile = true
  # }
}

provider "aws" {
  region = "us-east-2"

  default_tags {
    tags = {
      Project   = "harbour-window"
      ManagedBy = "terraform"
      Stack     = "bootstrap"
    }
  }
}
