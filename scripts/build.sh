#!/usr/bin/env bash
# Restore, build with warnings as errors, and check formatting.
set -euo pipefail
cd "$(dirname "$0")/.."

python3 scripts/check-docs.py
dotnet restore Colorly.slnx
dotnet build Colorly.slnx --configuration Release --no-restore -warnaserror
dotnet format Colorly.slnx --verify-no-changes --no-restore
