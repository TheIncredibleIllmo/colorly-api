#!/usr/bin/env bash
# Runs `flyway validate` + `flyway migrate` against the AppHost's SQL Server. The AppHost must be running.
set -euo pipefail
cd "$(dirname "$0")/.."

FLYWAY_PASSWORD="$(dotnet user-secrets list --project Colorly.AppHost | sed -n 's/^Parameters:sql-password = //p')"
if [ -z "$FLYWAY_PASSWORD" ]; then
  echo "No SQL password found. Start the AppHost once: dotnet run --project Colorly.AppHost" >&2
  exit 1
fi
export FLYWAY_PASSWORD

flyway() {
  docker run --rm --add-host=host.docker.internal:host-gateway \
    -v "$PWD/database:/flyway/sql:ro" \
    -e FLYWAY_URL="jdbc:sqlserver://host.docker.internal:14333;databaseName=ColorlyDb;encrypt=true;trustServerCertificate=true" \
    -e FLYWAY_USER=sa -e FLYWAY_PASSWORD \
    -e FLYWAY_IGNORE_MIGRATION_PATTERNS='*:pending,repeatable:missing' \
    flyway/flyway:13.15.0 "$@"
}

# Migrations that are not applied yet are expected here; without the pattern, validate fails on them.
flyway validate
flyway migrate
