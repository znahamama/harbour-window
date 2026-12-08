output "state_bucket" {
  description = "Pass to `terraform init -backend-config=\"bucket=...\"` in infra/envs/prod."
  value       = aws_s3_bucket.state.bucket
}

output "plan_role_arn" {
  description = "GitHub Actions secret or variable AWS_PLAN_ROLE_ARN."
  value       = aws_iam_role.plan.arn
}

output "deploy_role_arn" {
  description = "GitHub Actions secret or variable AWS_DEPLOY_ROLE_ARN."
  value       = aws_iam_role.deploy.arn
}
