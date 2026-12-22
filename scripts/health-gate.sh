#!/usr/bin/env bash
# Retries a readiness URL until it returns HTTP 200 (default: 24 attempts x 5 s = 2 min).
set -euo pipefail

url="${1:?Usage: health-gate.sh <url> [attempts] [delay_seconds]}"
attempts="${2:-24}"
delay="${3:-5}"

for i in $(seq 1 "$attempts"); do
  code=$(curl -sS -o /tmp/health-gate-body.txt -w "%{http_code}" "$url" || echo "000")
  if [ "$code" = "200" ]; then
    echo "Health gate passed ($url -> 200): $(cat /tmp/health-gate-body.txt)"
    exit 0
  fi
  echo "Attempt $i/$attempts: $url -> HTTP $code (retrying in ${delay}s)"
  sleep "$delay"
done

echo "Health gate failed for $url" >&2
cat /tmp/health-gate-body.txt >&2 || true
exit 1
