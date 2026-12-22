#!/usr/bin/env bash
# Confirms GET /version reports the expected build version prefix.
set -euo pipefail

url="${1:?Usage: version-check.sh <url> <expected_version>}"
expected="${2:?Usage: version-check.sh <url> <expected_version>}"

body=$(curl -fsSL "$url")
actual=$(jq -r '.version // ""' <<<"$body")
echo "Deployed version: $actual (expected prefix: $expected)"

if [[ "$actual" != "$expected"* ]]; then
  echo "Version mismatch: expected '$expected*', got '$actual'" >&2
  exit 1
fi
