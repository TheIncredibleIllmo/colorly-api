# Colorly database

Flyway migrations for `ColorlyDb`. Rules: [../docs/database/migration-strategy.md](../docs/database/migration-strategy.md). Schema: [../docs/database/schema.md](../docs/database/schema.md).

- `migrations/` — versioned (`V`), never edited after merge
- `repeatable/` — functions, views, stored procedures (`R__`), re-applied when changed

Run from the repo root, with Docker running:

```bash
dotnet run --project Colorly.AppHost   # starts SQL Server and applies migrations
./scripts/migrate.sh                   # re-applies changes while the AppHost is running
```

Connect from the VS Code SQL Server extension: server `localhost,14333`, user `sa`, database `ColorlyDb`, trust server certificate. The password is printed by `dotnet user-secrets list --project Colorly.AppHost`.

## Tests

```bash
dotnet test --project tests/Colorly.Api.IntegrationTests
```

Needs Docker, not the AppHost: the tests start their own SQL Server, migrate it with Flyway, and remove it afterwards. Your local data is not touched.
