#!/usr/bin/env bash
# Restore, build with warnings as errors, and check formatting.
set -euo pipefail
cd "$(dirname "$0")/.."

python3 scripts/check-docs.py
dotnet restore Colorlyb.slnx
dotnet build Colorlyb.slnx --configuration Release --no-restore -warnaserror
dotnet format Colorlyb.slnx --verify-no-changes --no-restore
