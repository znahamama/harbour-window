#!/usr/bin/env bash
# Waits until the live API runs the build this commit expects, so the smoke test never runs against a
# half-deployed API (docs/decisions/0012-ci-cd.md).
#
#   wait-for-api-build.sh <site-url>
#
# Run from a full-history checkout (fetch-depth: 0) of the commit under test. The expected build is the
# newest commit at or before HEAD that deploy-api.yml deploys (one touching api/ or that workflow). The live
# build is the X-Harbour-Window-Build header (a 12-character SHA). It must be that commit or a later one,
# on several reads in a row, because a rolling update briefly serves the old and new task side by side.
set -euo pipefail

site="${1:?usage: wait-for-api-build.sh <site-url>}"
site="${site%/}"
timeout="${WAIT_TIMEOUT_SECONDS:-1500}"
needed="${WAIT_CONSECUTIVE_READS:-6}"
interval=5

expected="$(git log -1 --format=%H HEAD -- api .github/workflows/deploy-api.yml)"
if [ -z "$expected" ]; then
  echo "No API commit at or before HEAD; nothing to wait for."
  exit 0
fi
echo "Waiting for the live API to run ${expected:0:12} or later (${needed} reads in a row, up to ${timeout}s)."

live_build() {
  # A unique query string misses CloudFront's cache, so the answer comes from a running task.
  curl -sS --max-time 10 -o /dev/null -D - "$site/v1/stations?build-check=$(date +%s%N)" 2>/dev/null \
    | tr -d '\r' | awk -F': ' 'tolower($1) == "x-harbour-window-build" { print $2 }'
}

includes_expected() {
  local commit
  # A build newer than this checkout (pushed while we wait) needs a fetch before git knows it.
  commit="$(git rev-parse -q --verify "$1^{commit}" 2>/dev/null)" \
    || { git fetch -q origin "+refs/heads/*:refs/remotes/origin/*" && commit="$(git rev-parse -q --verify "$1^{commit}" 2>/dev/null)"; } \
    || return 1
  git merge-base --is-ancestor "$expected" "$commit"
}

deadline=$((SECONDS + timeout))
streak=0
live=""
while :; do
  live="$(live_build || true)"
  if [ -n "$live" ] && includes_expected "$live"; then
    streak=$((streak + 1))
    echo "live build $live: ok ($streak/$needed)"
    [ "$streak" -ge "$needed" ] && exit 0
  else
    streak=0
    echo "live build ${live:-<none>}: not yet ${expected:0:12} or later"
  fi
  if [ "$SECONDS" -ge "$deadline" ]; then
    echo "::error::The live API still runs ${live:-an unknown build} after ${timeout}s, not ${expected:0:12} or later. Check the deploy-api run for that commit."
    exit 1
  fi
  sleep "$interval"
done
