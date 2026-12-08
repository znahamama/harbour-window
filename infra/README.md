# Infrastructure

Terraform for Harbour Window. Everything is in **us-east-2**, except the CloudFront-scoped
pieces (WAF web ACL, flat-rate plan subscription, and later the ACM certificate), which use the
`aws.us_east_1` provider alias.

```
bootstrap/       state bucket, GitHub OIDC roles (plan, deploy), AWS Budgets. Applied once, by hand.
envs/prod/       composes the modules
modules/
  network/       VPC, two public subnets, no NAT; security groups for the VPC link and the task
  ecr/           API image repository, keep-last-5 lifecycle rule
  ecs_service/   cluster, Cloud Map namespace + SRV service, task definition, Fargate service
  http_api/      HTTP API, VPC link, Cloud Map integration, ANY /v1/{proxy+}, stage throttling
  static_site/   S3 site bucket, CloudFront (site + /v1/*), WAF rate rule, flat-rate Free plan
scripts/
  sync-origin-verify.sh   copies the origin-verify secret from SSM into CloudFront
```

Request path: CloudFront → API Gateway HTTP API → VPC link → Cloud Map (SRV) → Fargate task.

## Secrets

The three SSM parameters (`/harbour-window/db/owner`, `/harbour-window/db/app`,
`/harbour-window/origin-verify`) were created by hand. Terraform uses only their names:

- ECS injects `/harbour-window/origin-verify` into the task as `OriginVerify__Secret`
  (`secrets` with `valueFrom`), so the value never enters Terraform state.
- CloudFront needs the same value as the literal `X-Origin-Verify` origin header, and the AWS
  provider has no write-only argument for it. So Terraform creates the API origin with a
  placeholder and ignores later origin changes, and `scripts/sync-origin-verify.sh` writes the
  real value with the AWS CLI. **Run it after every apply of `envs/prod`** and after rotating
  the parameter. Until it runs, `/v1/*` through CloudFront answers 403.
- To change an origin later: comment out `ignore_changes = [origin]` in
  `modules/static_site/main.tf` for one apply, then run the sync script again.

## Shared account

This account holds other projects, so:

- The GitHub OIDC provider already exists and is read with a data source, never managed here.
- Every IAM policy is limited to Harbour Window resources (`harbour-window-*` names,
  `/harbour-window/*` parameters, or the `Project=harbour-window` tag). Exceptions where AWS
  offers no usable resource scoping are commented in `bootstrap/policies.tf`.
- The budgets count only costs tagged `Project=harbour-window`. Activate the `Project` cost
  allocation tag once (Billing → Cost allocation tags) after the first tagged resources exist,
  or the budgets will show $0.

## Week-1 spike: first apply

Run from the repository root with your own AWS credentials. Nothing below has been applied yet.

### 1. Bootstrap (once)

```bash
cd infra/bootstrap
terraform init
terraform plan -out=tfplan -var 'budget_notification_emails=["<your-email>"]'
terraform apply tfplan
terraform output
```

Then move bootstrap's state into the bucket it just created: uncomment the `backend "s3"` block
in `bootstrap/versions.tf`, and run

```bash
terraform init -migrate-state -backend-config="bucket=harbour-window-tfstate-<account-id>"
rm -f terraform.tfstate terraform.tfstate.backup tfplan   # only after the migration succeeds
cd ../..
```

### 2. Image repository, then the image

```bash
cd infra/envs/prod
terraform init -backend-config="bucket=harbour-window-tfstate-<account-id>"
terraform apply -target=module.ecr -var image_tag=unused   # the tag is not used by this step

REPO=$(aws ecr describe-repositories --region us-east-2 --repository-names harbour-window-api \
  --query 'repositories[0].repositoryUri' --output text)
TAG=$(git rev-parse --short=12 HEAD)
aws ecr get-login-password --region us-east-2 | docker login --username AWS --password-stdin "${REPO%%/*}"
docker build --platform linux/arm64 -t "$REPO:$TAG" ../../../api
docker push "$REPO:$TAG"
```

Tags are immutable, so commit before building: the tag is the commit SHA.

### 3. Everything else

```bash
terraform plan -out=tfplan -var "image_tag=$TAG"
terraform apply tfplan          # waits for the ECS service to reach a steady state
../../scripts/sync-origin-verify.sh "$(terraform output -raw distribution_id)" "$(terraform output -raw api_origin_id)"
aws cloudfront wait distribution-deployed --id "$(terraform output -raw distribution_id)"
```

## Week-1 spike: what to confirm

1. **The whole path works, and the origin header reaches the task.**
   `curl -i "$(terraform output -raw site_url)/v1/hello"` returns `200` with the hello JSON.
   The app answers 403 to any `/v1` request without the right header, so a 200 proves the
   header arrived.
2. **No bypass.** `curl -i "$(terraform output -raw execute_api_endpoint)/v1/hello"` returns
   `403` with `content-type: application/problem+json`.
3. **The managed policies work on the Free plan.** The `/v1/*` behaviour uses
   `UseOriginCacheControlHeaders-QueryStrings` (cache) and `Managed-AllViewerExceptHostHeader`
   (origin request). Risk to check: that cache policy puts the `Host` header in the cache key,
   and CloudFront always forwards cache-key headers to the origin, so API Gateway may receive
   the CloudFront host name. If step 1 returns a 403 or 404 that is **not**
   `application/problem+json` (for example `{"message":"Not Found"}` from API Gateway), that is
   the cause: re-plan with `-var api_cache_policy_name=Managed-CachingDisabled` and record the
   result in an ADR. Also confirm the subscription in the CloudFront console (Pricing plan: Free).
4. **Cloud Map registers the task only after its health check passes.** Force a new deployment
   and watch both sides:

   ```bash
   CLUSTER=$(terraform output -raw ecs_cluster_name); SERVICE=$(terraform output -raw ecs_service_name)
   SD_ID=$(aws servicediscovery list-services --region us-east-2 \
     --query "Services[?Name=='api'].Id | [0]" --output text)
   aws ecs update-service --region us-east-2 --cluster "$CLUSTER" --service "$SERVICE" --force-new-deployment > /dev/null
   while true; do
     date -u +%T
     aws ecs list-tasks --region us-east-2 --cluster "$CLUSTER" --service-name "$SERVICE" --query taskArns --output text \
       | xargs aws ecs describe-tasks --region us-east-2 --cluster "$CLUSTER" \
           --query 'tasks[].[taskArn,lastStatus,healthStatus]' --output text --tasks
     aws servicediscovery get-instances-health-status --region us-east-2 --service-id "$SD_ID" --output text
     sleep 10
   done
   ```

   The new task should appear in Cloud Map (or turn `HEALTHY` there) only after ECS shows its
   `healthStatus` as `HEALTHY`.
5. **Monthly cost** in the AWS Pricing Calculator for us-east-2 (Fargate ARM64 0.25 vCPU / 1 GB,
   one public IPv4, HTTP API, VPC link, Cloud Map). Compare with the plan's ≈ US$13.20.

Logs: `aws logs tail "$(terraform output -raw api_log_group)" --region us-east-2 --follow`, and
`/harbour-window/http-api-access` for API Gateway's access log.
