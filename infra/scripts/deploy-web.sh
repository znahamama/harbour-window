#!/usr/bin/env bash
# Builds web/ and publishes it to the site bucket behind CloudFront.
#
#   infra/scripts/deploy-web.sh <site-bucket> <distribution-id>
#
# Cache headers:
#   assets/*    hashed file names: public, max-age=31536000, immutable
#   index.html  no-cache (browsers revalidate every load, so a deploy shows at once)
#   other files in web/public (favicon.svg): public, max-age=86400
#
# Old hashed assets are kept, not deleted: a tab opened before the deploy still loads its own
# lazy chunks (the station page). Order matters: assets first, then the other public files,
# then index.html, so the new index.html never points at a file that is not uploaded yet.
# Finally /index.html is invalidated. Needs: aws CLI v2, Node 22.12+, and credentials allowed to
# write the bucket and create invalidations.
set -euo pipefail

bucket="${1:?usage: $0 <site-bucket> <distribution-id>}"
distribution_id="${2:?usage: $0 <site-bucket> <distribution-id>}"
web_dir="$(cd "$(dirname "$0")/../../web" && pwd)"

cd "$web_dir"
npm ci --no-audit --no-fund
npm run lint
npm test
npm run build

aws s3 sync dist/assets "s3://$bucket/assets" --region us-east-2 --only-show-errors \
  --cache-control "public, max-age=31536000, immutable"

aws s3 sync dist "s3://$bucket" --region us-east-2 --only-show-errors \
  --exclude "assets/*" --exclude "index.html" \
  --cache-control "public, max-age=86400"

aws s3 cp dist/index.html "s3://$bucket/index.html" --region us-east-2 --only-show-errors \
  --cache-control "no-cache" --content-type "text/html; charset=utf-8"

invalidation_id="$(aws cloudfront create-invalidation --distribution-id "$distribution_id" \
  --paths "/index.html" --query Invalidation.Id --output text)"
echo "Invalidating /index.html ($invalidation_id)..."
aws cloudfront wait invalidation-completed --distribution-id "$distribution_id" --id "$invalidation_id"
echo "Deployed web/ to s3://$bucket."
