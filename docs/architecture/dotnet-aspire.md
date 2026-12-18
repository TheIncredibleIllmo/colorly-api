# .NET Aspire

Resolves pendings #10 (".NET Aspire is required").

## What Aspire is for here

.NET Aspire is the local-dev and deployment-topology orchestrator for the whole distributed system this project now is — backend API, SQL Server, Redis, Azure Service Bus emulator, Seq, and (once built) any Azure Functions. Instead of a hand-written `docker-compose.yml` plus manually wired connection strings, the **AppHost** project declares every dependency in C# and Aspire wires service discovery, connection strings, and OpenTelemetry export between them automatically.

This replaces the "Docker Compose for local dev" bullet from the original Week 1 setup plan — Aspire subsumes that role and adds a live dashboard.

## AppHost topology

```csharp
// AppHost/Program.cs
var builder = DistributedApplication.CreateBuilder(args);

// Fixed host port, so scripts/migrate.sh and database tools can reconnect.
var sql = builder.AddSqlServer("sql", port: 14333)
    .WithDataVolume();
var db = sql.AddDatabase("ColorlyDb");

// Flyway runs once per start, then exits. `database/` sits next to the AppHost folder.
var flyway = builder.AddContainer("flyway", "flyway/flyway", "13.15.0")
    .WithBindMount("../database", "/flyway/sql", isReadOnly: true)
    .WithEnvironment("FLYWAY_URL", "jdbc:sqlserver://sql:1433;databaseName=ColorlyDb;encrypt=true;trustServerCertificate=true")
    .WithEnvironment("FLYWAY_USER", "sa")
    .WithEnvironment("FLYWAY_PASSWORD", sql.Resource.PasswordParameter)
    .WithArgs("migrate")
    .WaitFor(db);

var redis = builder.AddRedis("cache");

var serviceBus = builder.AddAzureServiceBus("servicebus")
    .RunAsEmulator(); // local dev uses the Service Bus emulator container

var seq = builder.AddSeq("seq")
    .WithDataVolume();

// Meilisearch (paint search — see docs/architecture/search-strategy.md) runs as a plain
// container resource, same as it does in Azure Container Apps in every other environment —
// no emulator needed, the real image is small and fast enough to run locally as-is.
// The master key is generated once and kept in the AppHost's user secrets, so none is committed.
var searchKey = builder.AddParameter("meilisearch-master-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
var search = builder.AddContainer("meilisearch", "getmeili/meilisearch", "v1.11")
    .WithHttpEndpoint(targetPort: 7700, name: "http")
    .WithVolume("colorly-meilisearch-data", "/meili_data")
    .WithEnvironment("MEILI_MASTER_KEY", searchKey)
    .WithEnvironment("MEILI_NO_ANALYTICS", "true")
    .WithHttpHealthCheck("/health", endpointName: "http");

var api = builder.AddProject<Projects.Colorly_Api>("api")
    .WithReference(db)
    .WithReference(redis)
    .WithReference(serviceBus)
    .WithReference(seq)
    // The API and the Functions host both read Meilisearch__Url and Meilisearch__MasterKey.
    .WithEnvironment("Meilisearch__Url", search.GetEndpoint("http"))
    .WithEnvironment("Meilisearch__MasterKey", searchKey)
    .WaitFor(search)
    .WaitForCompletion(flyway);
// The Api project references the ServiceDefaults project (Colorly.Api/ServiceDefaults/)
// directly, not through AppHost — AddServiceDefaults() in its own Program.cs is what actually
// registers the default health checks/OpenTelemetry wiring; AppHost just orchestrates the resources.

// Frontend lives in a separate repo (colorly-web) — see
// docs/devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo.
// Path defaults to a sibling checkout; override via env var for a different local layout.
var webPath = builder.Configuration["WebRepoPath"] ?? "../../colorly-web"; // relative to the AppHost project folder
var web = builder.AddNpmApp("web", webPath)
    .WithReference(api)
    .WithHttpEndpoint(env: "PORT")
    .WithExternalHttpEndpoints();

builder.Build().Run();
```

Key points:
- `WithReference(db)` injects the connection string into the API project's configuration automatically — no manual connection string juggling.
- `RunAsEmulator()` on Service Bus means the async messaging pieces ([messaging.md](messaging.md)) run locally without a deployed namespace. **The AppHost needs nothing from Azure**; feature flags come from the API's `appsettings.json`, and Azure-backed integrations are off until configured; see [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md).
- The Next.js frontend is still orchestrated as an `AddNpmApp` resource, even though it's a separate repo now — `dotnet run` on the AppHost starts backend, frontend, database, cache, and broker together, one command for the whole stack, as long as both repos are cloned locally (see "Cross-repo local dev" below). This is the one place the two-repo split shows up as a real local-dev tradeoff, not just a documentation reorganization.

## Cross-repo local dev

`AddNpmApp("web", webPath)` needs the frontend checkout to actually exist on disk at that relative path — Aspire has no awareness that it's now a separate git repository, it just needs a folder with a `package.json`. The convention: clone both repos as siblings —

```
~/dev/
  colorly-api/     # this repo — AppHost runs from here
  colorly-web/
```

— which is what `../../colorly-web`, seen from `colorly-api/Colorly.AppHost/`, resolves to by default. A developer working only on the backend who hasn't cloned the frontend repo can still run the AppHost; `AddNpmApp` on a missing path fails that one resource, not the whole run, so SQL/Redis/Service Bus/API still start normally. [ide-setup-macos.md](../devops/ide-setup-macos.md) covers the VS Code side of running both repos together.

**Memory:** the AppHost caps SQL Server at 2 GB (`MSSQL_MEMORY_LIMIT_MB`), because it otherwise takes most of what Docker Desktop's VM has, and the VM also runs the Service Bus emulator with its own SQL Server, Azurite and Meilisearch. If Docker or a container still reports low free memory, raise Docker Desktop's memory (Settings, Resources) to 10 GB or more, and run `docker system prune` for old images.

**Apple Silicon Macs**: `AddSqlServer()`'s default container image (`mcr.microsoft.com/mssql/server`) has no native ARM64 build and runs under x86 emulation (Docker Desktop with Rosetta enabled) on M-series chips — functional, but slower to start and query than on Intel/cloud. The previously suggested `azure-sql-edge` swap is no longer an option: Azure SQL Edge was retired on 2025-09-30. If it becomes a real friction point, use a shared Azure SQL Basic database from the dev environment. See [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md) for what runs locally vs. what needs Azure, plus run profiles.

## Flyway integration

The `flyway` container in the topology above runs `flyway migrate` on every start, and `WaitForCompletion` holds the API until it succeeds. (`WithExplicitStart`, suggested earlier, would require starting it by hand.) See [../database/migration-strategy.md](../database/migration-strategy.md).

The SQL Server, database and Flyway part of this topology was run on Apple Silicon on 2026-12-16 with Aspire 13.6.5 and Flyway 13.15.0. Two things to keep in mind:

- The AppHost project needs a `<UserSecretsId>` (the Aspire templates add one). Without it the generated `sa` password isn't persisted and can stop matching the data volume on the next run.
- Aspire 17 changes the AppHost project format. This doc targets 13.x.

## Aspire dashboard

Running the AppHost opens the Aspire dashboard (structured logs, distributed traces, resource health, environment variables per resource) at `http://localhost:15888` by default. For this project it's the primary local debugging tool for the color-matching request path — you can see the HTTP request, the Wolverine handler span, and the SQL Server call as one connected trace, which is the same shape of trace OpenTelemetry produces in Azure Monitor once deployed (see [../observability/telemetry-strategy.md](../observability/telemetry-strategy.md)). Local and production observability use the same instrumentation code path.

The dashboard's per-resource health indicator is powered by the API project's own health checks (`/health`, `/alive`, extended with this project's actual dependencies) — see [../observability/health-checks.md](../observability/health-checks.md).

## Deployment

Aspire's manifest (`aspire manifest` / `azd init`) generates the deployment topology consumed by `azd` (Azure Developer CLI) or translated into the Terraform modules in [../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md) — Terraform remains the source of truth for actual provisioned Azure resources; Aspire's manifest is a reference for what needs to exist, not a replacement for Terraform.
