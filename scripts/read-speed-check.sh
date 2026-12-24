#!/usr/bin/env bash
# After a deploy: calls the catalog's main reads on the real database, and fails when one errors or is slow.
# The tests run against a small catalog on a fast machine, so only this sees what a person will see.
# Each read gets one free call (cold caches), then its best of three must be within the limit. The lists ask for 21
# paints: the app's own page size (20) could be answered from memory, and it is the database that is being checked.
set -euo pipefail

api="${1:?Usage: read-speed-check.sh <api_url> [max_seconds]}/api/v1"
max="${2:-3}"

body=$(mktemp)
trap 'rm -f "$body"' EXIT
failed=0

check() {
  local path="$1" best=999 code time
  for attempt in 0 1 2 3; do
    read -r code time <<<"$(curl -sS -m 30 -o "$body" -w '%{http_code} %{time_total}' "$api$path" || echo "000 30")"
    if [[ "$code" != 200 ]]; then
      if ((attempt == 0)); then sleep 5; continue; fi # the first call may still meet a starting app
      echo "FAIL  $path -> HTTP $code"
      failed=1
      return
    fi
    if ((attempt > 0)) && awk "BEGIN { exit !($time < $best) }"; then best="$time"; fi
  done
  if awk "BEGIN { exit !($best > $max) }"; then
    echo "SLOW  $path -> ${best}s (limit ${max}s)"
    failed=1
  else
    echo "ok    $path -> ${best}s"
  fi
}

check "/brands"
check "/explore/brands"
check "/paints?take=21"
paint=$(jq -r '.items[0].id // empty' "$body" 2>/dev/null || true)
check "/paints?take=21&sort=newest" # Admin > Paints opens with this one
check "/paints?take=21&sort=barcode"
check "/paints?take=21&sort=color&reverse=true"
check "/paints?take=21&q=red"
if [[ -n "$paint" ]]; then
  check "/paints/$paint"
  check "/paints/$paint/harmonies"
else
  echo "No paint in the catalog: its detail was not checked"
fi

exit "$failed"
