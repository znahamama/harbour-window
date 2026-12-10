# The edge: one CloudFront distribution on pay-as-you-go pricing, serving the private S3 site
# bucket by default and /v1/* from API Gateway. No WAF and no flat-rate plan: see
# docs/decisions/0002-cloudfront-edge.md.
#
# The aws.us_east_1 provider alias is kept for CloudFront-scoped resources. Nothing uses it: there
# is no custom domain and so no ACM certificate (docs/plan.md, decision 4).

data "aws_caller_identity" "current" {}

locals {
  s3_origin_id  = "site"
  api_origin_id = "api"

  # The API's public documentation: Scalar at /docs (it redirects to /docs/ and loads scalar.js,
  # scalar.aspnetcore.js and favicon.svg from there) and the document at /openapi/v1.json.
  api_docs_paths = ["/docs", "/docs/*", "/openapi/*"]
}

# ---------------------------------------------------------------------------
# Site bucket (private; CloudFront reads it through origin access control)
# ---------------------------------------------------------------------------

resource "aws_s3_bucket" "site" {
  bucket = "${var.name}-site-${data.aws_caller_identity.current.account_id}"
}

resource "aws_s3_bucket_ownership_controls" "site" {
  bucket = aws_s3_bucket.site.id
  rule {
    object_ownership = "BucketOwnerEnforced"
  }
}

resource "aws_s3_bucket_public_access_block" "site" {
  bucket                  = aws_s3_bucket.site.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_server_side_encryption_configuration" "site" {
  bucket = aws_s3_bucket.site.id
  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

resource "aws_cloudfront_origin_access_control" "site" {
  name                              = "${var.name}-site"
  description                       = "Harbour Window site bucket"
  origin_access_control_origin_type = "s3"
  signing_behavior                  = "always"
  signing_protocol                  = "sigv4"
}

data "aws_iam_policy_document" "site_bucket" {
  statement {
    sid       = "CloudFrontReadOnly"
    actions   = ["s3:GetObject"]
    resources = ["${aws_s3_bucket.site.arn}/*"]
    principals {
      type        = "Service"
      identifiers = ["cloudfront.amazonaws.com"]
    }
    condition {
      test     = "StringEquals"
      variable = "AWS:SourceArn"
      values   = [aws_cloudfront_distribution.this.arn]
    }
  }

  statement {
    sid       = "DenyInsecureTransport"
    effect    = "Deny"
    actions   = ["s3:*"]
    resources = [aws_s3_bucket.site.arn, "${aws_s3_bucket.site.arn}/*"]
    principals {
      type        = "*"
      identifiers = ["*"]
    }
    condition {
      test     = "Bool"
      variable = "aws:SecureTransport"
      values   = ["false"]
    }
  }
}

resource "aws_s3_bucket_policy" "site" {
  bucket = aws_s3_bucket.site.id
  policy = data.aws_iam_policy_document.site_bucket.json

  depends_on = [aws_s3_bucket_public_access_block.site]
}

# ---------------------------------------------------------------------------
# CloudFront
# ---------------------------------------------------------------------------

data "aws_cloudfront_cache_policy" "site" {
  name = "Managed-CachingOptimized"
}

# /v1/*: the API's Cache-Control headers decide what is cached (default TTL 0, so nothing is
# cached unless the API says so). Query strings are in the key; no headers, so Host is not
# forwarded (the managed UseOriginCacheControlHeaders-QueryStrings policy keys on Host, and
# API Gateway rejects CloudFront's host name with 403).
resource "aws_cloudfront_cache_policy" "api" {
  name        = "${var.name}-api"
  comment     = "Harbour Window /v1: honour origin Cache-Control, key on all query strings"
  min_ttl     = 0
  default_ttl = 0
  max_ttl     = 86400

  parameters_in_cache_key_and_forwarded_to_origin {
    enable_accept_encoding_gzip   = true
    enable_accept_encoding_brotli = true

    cookies_config {
      cookie_behavior = "none"
    }
    headers_config {
      header_behavior = "none"
    }
    query_strings_config {
      query_string_behavior = "all"
    }
  }
}

data "aws_cloudfront_origin_request_policy" "api" {
  name = "Managed-AllViewerExceptHostHeader"
}

# Serves index.html for app routes, so a direct visit to /stations/holyrood-buoy-2 works.
resource "aws_cloudfront_function" "spa_routing" {
  name    = "${var.name}-spa-routing"
  runtime = "cloudfront-js-2.0"
  comment = "Harbour Window: extensionless paths on the site bucket serve /index.html"
  publish = true
  code    = file("${path.module}/functions/spa-routing.js")
}

resource "aws_cloudfront_distribution" "this" {
  enabled             = true
  comment             = "Harbour Window: site and /v1 API"
  default_root_object = "index.html"
  is_ipv6_enabled     = true
  http_version        = "http2and3"

  origin {
    origin_id                = local.s3_origin_id
    domain_name              = aws_s3_bucket.site.bucket_regional_domain_name
    origin_access_control_id = aws_cloudfront_origin_access_control.site.id
  }

  origin {
    origin_id   = local.api_origin_id
    domain_name = var.api_domain_name

    custom_origin_config {
      origin_protocol_policy = "https-only"
      origin_ssl_protocols   = ["TLSv1.2"]
      http_port              = 80
      https_port             = 443
      origin_read_timeout    = 30 # API Gateway's own integration limit
    }

    # Placeholder only. infra/scripts/sync-origin-verify.sh writes the real value from SSM
    # (/harbour-window/origin-verify) straight to CloudFront after each apply, so the secret
    # never enters Terraform state. Until it runs, /v1/* answers 403.
    custom_header {
      name  = "X-Origin-Verify"
      value = "unset-run-sync-origin-verify"
    }
  }

  default_cache_behavior {
    target_origin_id       = local.s3_origin_id
    viewer_protocol_policy = "redirect-to-https"
    allowed_methods        = ["GET", "HEAD"]
    cached_methods         = ["GET", "HEAD"]
    cache_policy_id        = data.aws_cloudfront_cache_policy.site.id
    compress               = true

    function_association {
      event_type   = "viewer-request"
      function_arn = aws_cloudfront_function.spa_routing.arn
    }
  }

  ordered_cache_behavior {
    path_pattern             = "/v1/*"
    target_origin_id         = local.api_origin_id
    viewer_protocol_policy   = "redirect-to-https"
    allowed_methods          = ["GET", "HEAD", "OPTIONS"]
    cached_methods           = ["GET", "HEAD"]
    cache_policy_id          = aws_cloudfront_cache_policy.api.id
    origin_request_policy_id = data.aws_cloudfront_origin_request_policy.api.id
    compress                 = true
  }

  # Same origin, policies and origin-verify header as /v1/*; the app sends max-age=300 for these.
  dynamic "ordered_cache_behavior" {
    for_each = local.api_docs_paths
    content {
      path_pattern             = ordered_cache_behavior.value
      target_origin_id         = local.api_origin_id
      viewer_protocol_policy   = "redirect-to-https"
      allowed_methods          = ["GET", "HEAD"]
      cached_methods           = ["GET", "HEAD"]
      cache_policy_id          = aws_cloudfront_cache_policy.api.id
      origin_request_policy_id = data.aws_cloudfront_origin_request_policy.api.id
      compress                 = true
    }
  }

  restrictions {
    geo_restriction {
      restriction_type = "none"
    }
  }

  viewer_certificate {
    cloudfront_default_certificate = true # custom domain: decision 4, still open
  }

  lifecycle {
    # The origin-verify header value is managed by the sync script, not Terraform. To change
    # an origin later: comment this out for one apply, then run the sync script again.
    ignore_changes = [origin]
  }
}
