#!/usr/bin/env bash
# Inside the container. Registers once (AZP_TOKEN is only needed then), and keeps the registration in /azp.
set -euo pipefail
cd /azp/agent
if [[ ! -f .agent ]]; then
  cp -a /opt/agent/. .
  ./config.sh --unattended --replace --url "$AZP_URL" --auth PAT --token "$AZP_TOKEN" \
    --pool "$AZP_POOL" --agent "$AZP_AGENT" --work /azp/work --acceptTeeEula
fi
unset AZP_TOKEN
exec ./run.sh
