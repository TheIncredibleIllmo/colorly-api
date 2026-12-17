#!/usr/bin/env bash
# Runs the tests. The integration tests need Docker.
set -euo pipefail
cd "$(dirname "$0")/.."

dotnet test --project tests/Colorly.Api.IntegrationTests --configuration Release "$@"
