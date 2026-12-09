# 0002. CloudFront edge: pay-as-you-go, a custom /v1 cache policy, no WAF

- Status: accepted
- Date: 2026-12-08
- Found in: the week-1 infrastructure spike (first `envs/prod` apply, Dec 8 about 23:00 UTC)
- Supersedes: the plan's "Free flat-rate plan" edge with managed policies and a WAF rate rule

## Decision

1. The distribution runs on **CloudFront pay-as-you-go**. There is no flat-rate plan subscription.
2. `/v1/*` uses a **custom cache policy**, `harbour-window-api`: min TTL 0, default TTL 0, max
   TTL 86400; all query strings in the cache key; no headers; no cookies; gzip and brotli on. It
   keeps the AWS managed `Managed-AllViewerExceptHostHeader` origin request policy.
3. **No AWS WAF.** The web ACL and its association are removed. The edge relies on CloudFront
   caching plus API Gateway stage throttling on the `$default` stage: 5 requests/second steady,
   burst 20 (lowered from 20/50 on Dec 9 to cap the worst-case bill; checked live).

## Why

### The flat-rate Free plan is blocked by the organization

`terraform apply` failed on `aws_pricingplanmanager_subscription`:

> not authorized to perform: pricingplanmanager:CreateSubscription with an explicit deny in a
> service control policy

The deny comes from an SCP on the AWS organization the account belongs to
(`p-0icsepqo`), so it cannot be fixed from this account. Without the subscription the
distribution is billed pay-as-you-go.

### The managed cache policy sent CloudFront's host name to API Gateway

With `UseOriginCacheControlHeaders-QueryStrings`, `GET /v1/hello` through CloudFront answered
`403 {"message":"Forbidden"}` with `content-type: application/json`: API Gateway's own response,
not the app's `application/problem+json`. That policy keys on five headers, including `host`, and
CloudFront always forwards cache-key headers to the origin, so API Gateway received
`Host: d1uc3bnsk2jxgl.cloudfront.net` and rejected it before routing. Reproduced directly:
`curl -H "Host: d1uc3bnsk2jxgl.cloudfront.net" https://xw9spfm8af.execute-api.us-east-2.amazonaws.com/v1/hello`
returns the same 403, and the API Gateway access log has no entry for either request.

`Managed-CachingDisabled` would fix the 403 but drop edge caching, which the plan relies on to
keep repeat reads off API Gateway. The flat-rate plan allows only managed policies; pay-as-you-go
allows custom ones. So we use a custom policy that does what the managed one was chosen for
(honour the API's `Cache-Control`, key on query strings) without keying on `Host`. With default
TTL 0, nothing is cached unless the API sends `Cache-Control: max-age` or `s-maxage`.

### WAF is no longer free

On the flat-rate plan, WAF was included. On pay-as-you-go it would cost about $6/month plus
request charges for one rate rule, close to half the rest of the bill. We drop it.

What we lose: **per-IP rate limiting.** API Gateway's stage throttle is global, so one client
sending more than 5 requests/second to uncached URLs (for example by varying a query string)
gets everyone else `429`s too. CloudFront caching absorbs repeated requests for the same URL, and
the app's handlers are cheap in-memory reads, so this is an availability risk, not a database
risk: no request can reach Neon.

What it also changes: **the bill has no ceiling any more.** The Free plan had no overage charges.
On pay-as-you-go, every request CloudFront serves above 10 million a month is billed, and
everything that passes the throttle is billed by API Gateway. A client running at exactly the
throttle limit (5 requests/second) for a 730-hour month sends about 13.1 million requests: about
$13 at API Gateway ($1.00 per million) and about $3 at CloudFront (3.1 million over the free 10
million, at $0.01 per 10,000), so about **$16 on top of the normal bill**. (At the earlier 20
requests/second limit it was about $94.) The throttle caps only the API Gateway part: CloudFront
also bills the requests API Gateway rejects with `429`, so a client sending faster than the limit
raises the CloudFront part without bound, at $1 per million requests. The AWS Budgets alerts at
$15 and $25 warn about this; they do not stop it. If it happens: add the WAF back with the rate rule
(Terraform history has it), or block the client with a CloudFront Function.

## Prices used (read Dec 8, 2026; US region; the pages show no "last updated" date)

CloudFront pay-as-you-go ([pricing page](https://aws.amazon.com/cloudfront/pricing/pay-as-you-go/)):

| Item | Price |
| --- | --- |
| Always Free tier, each month | 1 TB data transfer out, 10,000,000 HTTP/HTTPS requests, 2,000,000 CloudFront Function invocations |
| Data transfer out to the internet, US/Mexico/Canada | first 1 TB free, then $0.085/GB for the next 9 TB |
| HTTPS requests, US | $0.0100 per 10,000 (after the free 10 million) |
| Data transfer to origin, US | $0.020/GB; origin fetches from AWS origins are free |
| Invalidations | first 1,000 paths a month free, then $0.005 per path |

For reference, the flat-rate plans ([pricing page](https://aws.amazon.com/cloudfront/pricing/)):
Free $0, Pro $15, Business $200, Premium $1,000 a month; Free includes 1M requests, 100 GB and
5 WAF rules, with no overage charges.

AWS WAF ([pricing page](https://aws.amazon.com/waf/pricing/), "pricing through January 31, 2027"):

| Item | Price |
| --- | --- |
| Web ACL | $5.00/month, prorated hourly |
| Rule | $1.00/month, prorated hourly |
| Requests | $0.60 per million |

The WAF page announces a new model from February 1, 2027: no web ACL or rule charges, but
$0.01/hour per protected resource (about $7.30/month) plus $0.60 per million requests. Either way
one rate rule on one distribution costs about $6–7.30/month before request charges.

## Monthly cost

At the plan's expected traffic (well under 1 million requests and 100 GB a month), CloudFront
stays inside the Always Free tier: **$0**. Only the S3 line changes: the flat-rate plan's 5 GB of S3
credits are gone, but the site is well under 1 GB (about $0.02). The estimate stays at
**≈ US$13.20/month**, the same as the plan's Free-plan figure. Keeping WAF would have made it
about $19–20.

## Consequences

- Terraform: `modules/static_site` drops `aws_wafv2_web_acl`, the distribution's `web_acl_id`,
  `aws_pricingplanmanager_subscription` and the `flat_rate_plan_tier`,
  `api_cache_policy_name` and `rate_limit_per_5_minutes` variables, and adds
  `aws_cloudfront_cache_policy.api`. The `aws.us_east_1` alias stays for the ACM certificate
  (decision 4).
- The GitHub deploy role (`bootstrap/policies.tf`) loses its WAF and `pricingplanmanager`
  permissions and gains `cloudfront:Create/Update/DeleteCachePolicy`. This needs a bootstrap
  apply before CI deploys `envs/prod`.
- `429` now means API Gateway throttling only.
- Removing the WAF and moving the cache policy in one apply failed: Terraform deleted the web ACL
  in parallel with the distribution update (the distribution no longer referenced it), and WAF
  refused with `WAFAssociatedItemException`. Fixed by a targeted apply of the distribution
  first. Expect the same ordering problem whenever a resource the distribution references is
  removed in the same apply.
