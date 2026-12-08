#!/usr/bin/env bash
# Copies the origin-verify secret from SSM into the CloudFront distribution's API origin
# (X-Origin-Verify custom header), so the secret never passes through Terraform state.
#
# Run after every `terraform apply` of infra/envs/prod, and after rotating the parameter.
# Needs: aws CLI v2, jq, credentials allowed to read /harbour-window/origin-verify and to
# update the distribution.
#
#   infra/scripts/sync-origin-verify.sh <distribution-id> [origin-id]
#
# The secret is never printed.
set -euo pipefail

distribution_id="${1:?usage: $0 <distribution-id> [origin-id]}"
origin_id="${2:-api}"
parameter_name="/harbour-window/origin-verify"
header_name="X-Origin-Verify"

workdir="$(mktemp -d)"
trap 'rm -rf "$workdir"' EXIT
chmod 700 "$workdir"

secret="$(aws ssm get-parameter --region us-east-2 --name "$parameter_name" --with-decryption \
  --query Parameter.Value --output text)"
if [[ -z "$secret" ]]; then
  echo "error: $parameter_name is empty" >&2
  exit 1
fi

aws cloudfront get-distribution-config --id "$distribution_id" --output json > "$workdir/current.json"
etag="$(jq -r '.ETag' "$workdir/current.json")"

if ! jq -e --arg origin "$origin_id" '.DistributionConfig.Origins.Items[] | select(.Id == $origin)' \
  "$workdir/current.json" > /dev/null; then
  echo "error: distribution $distribution_id has no origin with id '$origin_id'" >&2
  exit 1
fi

current_value="$(jq -r --arg origin "$origin_id" --arg header "$header_name" '
  .DistributionConfig.Origins.Items[] | select(.Id == $origin)
  | (.CustomHeaders.Items // [])[] | select(.HeaderName == $header) | .HeaderValue' "$workdir/current.json")"
if [[ "$current_value" == "$secret" ]]; then
  echo "$header_name on origin '$origin_id' is already current; nothing to do."
  exit 0
fi

# Replace (or add) the header on the API origin only; keep every other header and origin.
SECRET="$secret" jq --arg origin "$origin_id" --arg header "$header_name" '
  .DistributionConfig
  | .Origins.Items |= map(
      if .Id == $origin then
        .CustomHeaders.Items = (((.CustomHeaders.Items // []) | map(select(.HeaderName != $header)))
                                + [{HeaderName: $header, HeaderValue: env.SECRET}])
        | .CustomHeaders.Quantity = (.CustomHeaders.Items | length)
      else . end)' "$workdir/current.json" > "$workdir/updated.json"

aws cloudfront update-distribution --id "$distribution_id" --if-match "$etag" \
  --distribution-config "file://$workdir/updated.json" --query 'Distribution.Status' --output text

echo "Updated $header_name on origin '$origin_id'. CloudFront is deploying the change (a few minutes):"
echo "  aws cloudfront wait distribution-deployed --id $distribution_id"
