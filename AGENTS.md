# colorly-api

Backend, database and infrastructure for Colorly. Full design index: [docs/README.md](docs/README.md).

Baseline: .NET 10 LTS / C# 14.

**Current state:** the database, the Aspire AppHost, `Colorly.Api` (health, feature flags, brands and their categories; Explore (brands, categories, filtered and cached paint lists; the same filters on Favorites and Existences), view with equivalents, create and edit paints; camera color match and combining paints (signed in); CSV catalog import; favorites and Existences; your own recipes, converting one to another brand and its predicted color; harmonies of a paint and two-paint mixes from your own paints; shopping list, low stock and painting projects with private photos; the closest paints to a whole palette; paint lookup by barcode or brand code and by photo; typo-tolerant text search on Meilisearch, with SQL as the fallback; CORS for the web app; `GET /version`; profile photos, erasing your own account, Admin user search, role changes, suspension and restore, and Admin brands with logo upload), `Colorly.Functions` (imports the queued catalog batches), `Colorly.Core` (rules both share), unit tests and integration tests exist. The API validates Entra External ID tokens (dev tenant) and guards Admin routes; no web sign-in yet. Running the AppHost needs Azure Functions Core Tools (`func`) and Docker (it also starts Meilisearch).

## Commands

```bash
./scripts/build.sh                      # restore, build with warnings as errors, format check
./scripts/test.sh                       # unit tests, then integration tests (these need Docker, not the AppHost)
dotnet test --project tests/Colorly.Api.Tests   # the unit tests alone: fast, no Docker
dotnet run --project Colorly.AppHost    # SQL Server, Flyway, Service Bus and storage emulators, Meilisearch, API, Functions
./scripts/migrate.sh                    # re-apply database changes while the AppHost runs
```

## Decisions

| Area | Use | Details |
|---|---|---|
| Endpoints | Minimal APIs, `TypedResults`, versioned route group | [backend-architecture](docs/architecture/backend-architecture.md) |
| CQRS | No mediator: each endpoint runs its validator and calls its static handler; `ServiceBusSender` for queues | same |
| Layout | Vertical slices, one file per use case in `Colorly.Api/Features/` | same |
| Validation | FluentValidation only | same |
| Data access | Dapper and stored procedures, no EF Core | [schema](docs/database/schema.md) |
| Migrations | Flyway; `database/` is the source of truth for SQL | [migration-strategy](docs/database/migration-strategy.md) |
| Local orchestration | Aspire AppHost, no docker-compose | [dotnet-aspire](docs/architecture/dotnet-aspire.md) |
| Tests | xUnit v3 on Microsoft.Testing.Platform; unit tests in `Colorly.Api.Tests`; Testcontainers, not database mocks, for integration | [testing-strategy](docs/testing/testing-strategy.md) |
| CI/CD | Azure Pipelines | [ci-cd-strategy](docs/devops/ci-cd-strategy.md) |

## Rules

- This repo is public. Never commit `appsettings.Development.json`, secrets, or tenant and client ids. They go in .NET User Secrets; Key Vault comes later.
- Prefix projects with `Colorly.` and repos or resources with `colorly-`.
- Work on a feature branch and open a pull request. Never commit or push to `main`.
- Never edit a merged versioned (`V`) migration; add a new one. Functions, views and procedures are repeatable (`R__`).
- Package versions go only in `Directory.Packages.props`.
- Docs live with the code they describe: web app docs in `colorly-web/docs`, API, database, infrastructure and product-wide docs in `docs/` here. Link to the other repo by its full GitHub address, never a `../` path. `./scripts/check-docs.py` (part of `build.sh`) checks it; see [docs/README.md](docs/README.md#where-docs-live).
- Every Admin-only route implements `IAdminEndpoint`, which requires the Admin role. Routes for the caller's own data implement `IUserEndpoint`, which requires sign-in; take the user id from the token (`user.UserId()`), never from the request.
- Every new validator and every pure helper gets a unit test in `tests/Colorly.Api.Tests`; every new route gets an integration test.
- No unused `using` directives (build warning IDE0005). The `.agents/` folder mirrors `.claude/` (rules, skills, and hooks) for this repo.
- Claude and Antigravity share the work: who does what, how decisions are made and how Claude runs Antigravity are in [docs/workflows/agent-orchestration.md](docs/workflows/agent-orchestration.md).
- Everything deployed runs in .NET's Production mode; Development is a laptop or the build agent only. Never put the test sign-in key on Azure: the apps refuse to start with it.
- A new list a person can add to needs a maximum (`Common/Limits/PersonalLimits.cs`) and a line in `sp_EraseUser` and `scripts/purge-e2e-data.sh`.
- Flow `CancellationToken` from the endpoint; use `TimeProvider`, not `DateTime.UtcNow`.
