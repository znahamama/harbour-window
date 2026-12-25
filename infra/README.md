# Infrastructure

Terraform for Harbour Window. Everything is in **us-east-2**. The `aws.us_east_1` provider alias
is kept for CloudFront-scoped resources, but nothing uses it: there is no custom domain, so no ACM
certificate (`docs/plan.md`, decision 4). There is no WAF and no flat-rate plan: see
`docs/decisions/0002-cloudfront-edge.md`.

```
bootstrap/       state bucket, GitHub OIDC roles (plan, deploy), AWS Budgets. Applied once, by hand.
envs/prod/       composes the modules
modules/
  network/       VPC, two public subnets, no NAT; security groups for the VPC link and the task
  ecr/           API image repository, keep-last-5 lifecycle rule
  ecs_service/   cluster, Cloud Map namespace + SRV service, task definition, Fargate service
  http_api/      HTTP API, VPC link, Cloud Map integration, ANY /v1/{proxy+} and GET /docs, /docs/{proxy+},
                 /openapi/{proxy+}, stage throttling
  static_site/   S3 site bucket, CloudFront pay-as-you-go (site, /v1/*, and /docs, /docs/*, /openapi/* to
                 the API), custom harbour-window-api cache policy, SPA-routing CloudFront Function
                 (functions/spa-routing.js) on the default behaviour
  observability/ SNS alarm topic (email), "no successful ingestion in 60 minutes", "source failing"
                 (ERDDAP, ECCC) and "task restarted" alarms, EventBridge rule logging the API's stopped tasks
scripts/
  sync-origin-verify.sh   copies the origin-verify secret from SSM into CloudFront
  deploy-web.sh           lint, test and build web/, upload to the site bucket, invalidate /index.html
  live-image-tag.sh       the image tag the ECS service runs now (infra plans keep it)
  check-image-only-plan.sh  fails unless a saved plan changes only the API task definition and service
```

## CI/CD (GitHub Actions)

See `docs/decisions/0012-ci-cd.md`. In short:

| Workflow | When | What |
| --- | --- | --- |
| `ci.yml` | every push and PR | API build, tests (Testcontainers) and contract drift; web client drift, lint, tests, build |
| `deploy-api.yml` | `main`, `api/**` | tests → arm64 image (tag = 12-char SHA) → migration bundle against Neon → `terraform apply` of the new tag only → smoke |
| `deploy-web.yml` | `main`, `web/**` | `scripts/deploy-web.sh` → smoke |
| `infra.yml` | PRs and `main`, `infra/**` | PR: plan with the plan role, posted as a comment. `main`: plan and apply in the `prod` environment (owner approval), origin-verify sync → smoke |
| `smoke.yml` | after each deploy, or by hand | waits until the live API's `X-Harbour-Window-Build` is this commit's API build or later, then the Playwright tests in `e2e/` against `SITE_URL` |

Repository variables: `AWS_REGION`, `AWS_PLAN_ROLE_ARN`, `AWS_DEPLOY_ROLE_ARN`, `TF_STATE_BUCKET`,
`SITE_BUCKET`, `DISTRIBUTION_ID`, `SITE_URL`, `ECR_REPOSITORY`, `ECS_CLUSTER`, `ECS_SERVICE`.
Secret: `TF_VAR_alarm_email`. A change to bootstrap (the CI roles' policies) is still applied by hand.

## Alarms

All four alarms email the budget address through the `harbour-window-alarms` SNS topic. Pass it as
`TF_VAR_alarm_email` when planning `envs/prod`; it is a sensitive variable and is not in the
repository. AWS sends a confirmation email when the subscription is created, and nothing is delivered
until it is confirmed.

| Alarm | Fires when | Source |
| --- | --- | --- |
| `harbour-window-no-ingestion-60m` | twelve 5-minute periods in a row with no `IngestionSucceeded` | metric filter `{ $.EventId = 2001 }` on `/harbour-window/api` |
| `harbour-window-source-failing-erddap`, `harbour-window-source-failing-eccc` | more than half of that source's polls failed, averaged over the last hour | metric filter on EventId 2002, value `$.State.FailedPercent`, dimension `Source` |
| `harbour-window-task-restarted` | the API task stopped, other than for a deployment or by hand | EventBridge → `/aws/events/harbour-window-ecs-tasks` → metric filter |

- The worker logs `IngestionSucceeded` (EventId 2001) when at least one source answered (ok or
  no new data) and the tick's write committed. A tick where every source failed, or whose write
  failed, does not count. Missing data counts as breaching, so a task that logs nothing alarms too.
- The worker logs `SourcePolled` (EventId 2002) for each source on every tick. When a source alarm
  fires, the reasons are in `ingestion_runs.error` and in the `Polly` warnings in the API log.
- Every stopped task is logged in `/aws/events/harbour-window-ecs-tasks` (14 days), deployments
  included, so the reason for a restart can be read there.
- Both log groups, and the HTTP API access log, keep 14 days.

## Deploying the web app

```bash
cd infra/envs/prod
../../scripts/deploy-web.sh "$(terraform output -raw site_bucket)" "$(terraform output -raw distribution_id)"
```

Hashed files under `assets/` get `Cache-Control: public, max-age=31536000, immutable`, `index.html`
gets `no-cache`, and other public files (`favicon.svg`) a day. Old hashed assets are kept so tabs
opened before a deploy can still load their lazy chunks. Only `/index.html` is invalidated.

**SPA routing.** The default behaviour runs a CloudFront Function on viewer requests: a path whose
last segment has no dot (`/`, `/stations/holyrood-buoy-2`) is served `/index.html`, and the app
routes in the browser. It is attached to the default behaviour only, so `/v1/*`, `/docs` and
`/openapi/*` never run it and API 404s stay `application/problem+json`. A distribution-wide
custom error response would have turned those into `index.html` too.

Checks after a deploy:

- `curl -sI "$(terraform output -raw site_url)/stations/holyrood-buoy-2"` is `200`, `text/html`,
  `cache-control: no-cache`.
- `curl -sI "$(terraform output -raw site_url)/v1/stations/nowhere"` is still `404`,
  `application/problem+json`.
- An `assets/*.js` file shows `cache-control: public, max-age=31536000, immutable`.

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
   `curl -i "$(terraform output -raw site_url)/v1/sources"` returns `200` with the sources JSON.
   The app answers 403 to any `/v1` request without the right header, so a 200 proves the
   header arrived.
2. **No bypass.** `curl -i "$(terraform output -raw execute_api_endpoint)/v1/sources"` returns
   `403` with `content-type: application/problem+json`, and so does `/docs/` on the same host.
3. **The public docs.** Open `$(terraform output -raw site_url)/docs` in a browser: Scalar renders
   the six `/v1` operations, with the "Not for navigation" notice at the top. The page loads only
   `/docs/` (after a 302 from `/docs`), `/docs/scalar.js`, `/docs/scalar.aspnetcore.js`,
   `/docs/favicon.svg` and `/openapi/v1.json`, all `200` with `Cache-Control: public, max-age=300`;
   none comes from a CDN. Example requests use the page's own origin (the document's server is `/`).
4. **The `/v1/*` policies.** The behaviour uses the custom `harbour-window-api` cache policy
   (no headers in the key, so `Host` is not forwarded) and `Managed-AllViewerExceptHostHeader`
   (origin request). A 403 or 404 from step 1 that is **not** `application/problem+json`
   (for example `{"message":"Forbidden"}`) means API Gateway received the wrong `Host`: see
   ADR 0002. Request a cacheable URL twice: `X-Cache` should go from `Miss from cloudfront` to
   `Hit from cloudfront`.
5. **Cloud Map registers the task only after its health check passes.** Force a new deployment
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
6. **Monthly cost** in the AWS Pricing Calculator for us-east-2 (Fargate ARM64 0.25 vCPU / 1 GB,
   one public IPv4, HTTP API, VPC link, Cloud Map). Compare with the plan's ≈ US$13.20.

Logs: `aws logs tail "$(terraform output -raw api_log_group)" --region us-east-2 --follow`, and
`/harbour-window/http-api-access` for API Gateway's access log.
