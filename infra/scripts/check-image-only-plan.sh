#!/usr/bin/env bash
# Fails unless a saved plan of envs/prod changes nothing but the API's task definition and ECS
# service. deploy-api.yml runs it before applying, so an API deploy can never carry infra changes
# that have not been approved through infra.yml's prod environment.
#
#   infra/scripts/check-image-only-plan.sh <plan-file>     (run from infra/envs/prod)
set -euo pipefail

plan="${1:?usage: $0 <plan-file>}"
allowed=(
  "module.ecs_service.aws_ecs_task_definition.api"
  "module.ecs_service.aws_ecs_service.api"
)

changes="$(terraform show -json "$plan" | jq -r '
  .resource_changes[]
  | select(.mode == "managed")
  | select(.change.actions != ["no-op"])
  | "\(.address) \(.change.actions | join(","))"')"

unexpected="$(printf '%s\n' "$changes" | grep -v '^$' | grep -vE "^($(IFS='|'; echo "${allowed[*]//./\\.}")) " || true)"

printf 'Planned changes:\n%s\n' "${changes:-  (none)}"
if [[ -n "$unexpected" ]]; then
  printf '\nThis plan changes more than the API image:\n%s\n' "$unexpected" >&2
  echo "Apply the pending infrastructure through infra.yml (prod approval) first, then re-run this deploy." >&2
  exit 1
fi
