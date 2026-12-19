#!/usr/bin/env bash
# Runs the unit tests, then the integration tests. Only the integration tests need Docker.
set -euo pipefail
cd "$(dirname "$0")/.."

dotnet test --project tests/Colorlyb.Api.Tests --configuration Release "$@"
dotnet test --project tests/Colorlyb.Api.IntegrationTests --configuration Release "$@"
