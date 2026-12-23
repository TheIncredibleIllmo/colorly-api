#!/usr/bin/env bash
# Confirms GET /version reports the expected build version prefix.
# A deploy answers /health/ready before the app has restarted onto the new build, so the old version can still answer
# for a short while: this retries (VERSION_CHECK_ATTEMPTS times, VERSION_CHECK_DELAY seconds apart) before it fails.
set -euo pipefail

url="${1:?Usage: version-check.sh <url> <expected_version>}"
expected="${2:?Usage: version-check.sh <url> <expected_version>}"
attempts="${VERSION_CHECK_ATTEMPTS:-18}"
delay="${VERSION_CHECK_DELAY:-10}"

actual=""
for ((attempt = 1; attempt <= attempts; attempt++)); do
  body=$(curl -fsSL "$url" || true)
  actual=$(jq -r '.version // ""' <<<"${body:-{\}}" 2>/dev/null || true)
  echo "Deployed version: ${actual:-<no answer>} (expected prefix: $expected), attempt $attempt of $attempts"
  if [[ "$actual" == "$expected"* ]]; then
    exit 0
  fi
  if ((attempt < attempts)); then sleep "$delay"; fi
done

echo "Version mismatch: expected '$expected*', got '${actual:-<no answer>}'" >&2
exit 1
