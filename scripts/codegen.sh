#!/usr/bin/env bash
# Regenerates Wolverine's handler code in Colorly.Api/Internal/Generated. Run it after adding a handler or changing what
# one takes; commit the result. CI fails when the committed code is not what this writes.
# Usage: ./scripts/codegen.sh [Debug|Release]   (Release reuses build.sh's build)
set -euo pipefail
cd "$(dirname "$0")/.."

configuration="${1:-Debug}"
rm -rf Colorly.Api/Internal/Generated
[ "$configuration" = "Release" ] || dotnet build Colorly.Api --configuration "$configuration" --verbosity quiet --nologo

# The command reads the handlers, not the services: these placeholders only let the app build its configuration.
ConnectionStrings__servicebus="Endpoint=sb://localhost:1;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=unused;UseDevelopmentEmulator=true;" \
ConnectionStrings__ColorlyDb="Server=localhost,1;User Id=sa;Password=unused;TrustServerCertificate=true" \
Meilisearch__Url="" DocumentIntelligence__Endpoint="" \
  dotnet run --project Colorly.Api --configuration "$configuration" --no-build --no-launch-profile -- codegen write > /dev/null
echo "Wrote $(find Colorly.Api/Internal/Generated -name '*.cs' | wc -l | tr -d ' ') files to Colorly.Api/Internal/Generated"
