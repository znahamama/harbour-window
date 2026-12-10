#!/usr/bin/env bash
# Prints the image tag the ECS service runs now, so a Terraform plan of envs/prod keeps it.
#
#   infra/scripts/live-image-tag.sh <cluster> <service>
#
# infra.yml passes this as image_tag: an infra change must never roll the API back to an older image.
# Only deploy-api.yml moves the tag forward.
set -euo pipefail

cluster="${1:?usage: $0 <cluster> <service>}"
service="${2:?usage: $0 <cluster> <service>}"

task_definition="$(aws ecs describe-services --region us-east-2 --cluster "$cluster" --services "$service" \
  --query 'services[0].taskDefinition' --output text)"
image="$(aws ecs describe-task-definition --region us-east-2 --task-definition "$task_definition" \
  --query 'taskDefinition.containerDefinitions[0].image' --output text)"

tag="${image##*:}"
if [[ -z "$tag" || "$tag" == "$image" || "$tag" == "None" ]]; then
  echo "Could not read the live image tag of $cluster/$service" >&2
  exit 1
fi
echo "$tag"
