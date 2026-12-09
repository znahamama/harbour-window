# Harbour Window: rules for Claude Code

## Git

- Never run `git commit` or `git push`. The owner commits and pushes by hand.
- Finish every task by saying it is ready to commit and giving a one-sentence commit message.
- Never add `Co-Authored-By` or any other attribution trailer to commit messages, PR text or files.

## Deploying

- Claude runs the deploy commands itself (terraform init/plan/apply, image build and push, scripts in `infra/scripts/`) instead of handing them to the owner. This replaces the earlier "stop before any `terraform apply`" rule.
- Show the owner each `terraform plan` summary before applying it, then continue without waiting.
- If AWS credentials expire, stop and ask the owner to run `aws login --region us-east-2`.
- The Git rules above still apply: never `git commit` or `git push`.

## The plan

- `docs/plan.md` is the build plan. Follow it, and ask before deviating from it (versions, architecture, task order, scope).
- Record real choices as short ADRs in `docs/decisions/`.

## AWS

- Region is **us-east-2** only; the account allows no other region for regular resources.
- CloudFront-scoped resources (the WAF web ACL with `scope = "CLOUDFRONT"`, and the ACM certificate for CloudFront) must be created in us-east-1 through a provider alias:

  ```hcl
  provider "aws" {
    alias  = "us_east_1"
    region = "us-east-1"
  }
  ```

  Nothing else goes in us-east-1.
- This AWS account holds other projects. Every IAM policy must be scoped to Harbour Window resources; SSM access is limited to `arn:aws:ssm:us-east-2:<account>:parameter/harbour-window/*`.

## Secrets

Secrets already exist in SSM Parameter Store (us-east-2), created by hand:

| Parameter | Holds |
| --- | --- |
| `/harbour-window/db/owner` | Neon owner-role connection string (migrations only) |
| `/harbour-window/db/app` | Neon least-privilege app-role connection string (the running task) |
| `/harbour-window/origin-verify` | Value of CloudFront's `X-Origin-Verify` header |

Terraform references them **by name only** (ARNs built from the name, or ECS `secrets` with `valueFrom`). Never read their values with a `data "aws_ssm_parameter"` block, never write them to Terraform state, files, logs or GitHub.

## Database

- Neon runs **Postgres 18.7** in region **aws-us-east-2**. Local Postgres (docker-compose, Testcontainers) uses the same major version, 18.
- Claude may apply **additive** migrations to Neon without asking: new tables, new nullable columns, new rows, and data fixes to seed rows. Use the owner connection string from SSM (`/harbour-window/db/owner`), passed through `HARBOURWINDOW_MIGRATIONS_CONNECTION`, never printed. List every migration applied, and what it changed, in the task summary.
- Ask first before applying any migration that drops, renames or retypes anything, or deletes data.
