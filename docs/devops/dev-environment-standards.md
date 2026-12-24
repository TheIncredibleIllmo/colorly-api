# Dev Environment Standards

Resolves pendings #5 (".editorconfig, central NuGet Package Manager, and CLAUDE.md files required").

This is documentation-only for now (planning phase) — the actual files below get created at each repo's root once implementation starts. Content is specified here so there's no ambiguity about what they should contain when that happens.

For IDE/workspace setup specifically (the project runs via VS Code on macOS, not Visual Studio — see why), see [ide-setup-macos.md](ide-setup-macos.md).

## Repository split: two GitHub repos, not a monorepo

**GitHub** is the git platform. The backend and frontend live in two separate repositories, not one:

| Repo | Contains | Why separate |
|---|---|---|
| **`colorly-api`** | .NET API (`Features/`, `Common/`), `Colorly.AppHost`, `database/` (Flyway — DB migrations ship with the backend that owns the schema, not on their own), `infra/terraform/` (provisions the Azure resources the API depends on), `Colorly.Api.Tests`/`Colorly.Api.IntegrationTests` | One deploy target (Azure App Service via Azure Pipelines — see [ci-cd-strategy.md](ci-cd-strategy.md)), one language/toolchain (.NET), one CI runtime |
| **`colorly-web`** | Next.js app — full layout already specified in [colorly-web/docs/folder-structure.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/folder-structure.md) | Its own App Service app and pipeline (Node build, zip of the Next.js `standalone` output; see [hosting-and-domain.md](hosting-and-domain.md)), different toolchain (Node), independent release cadence and version from the API ([versioning.md](versioning.md)) |

Splitting also means each repo's CI only ever runs the toolchain it actually needs — a docs-only or SQL-only backend PR never spins up `npm ci`, and a copy-only frontend PR never spins up a Testcontainers SQL Server. [ide-setup-macos.md](ide-setup-macos.md) covers running both together locally; [ci-cd-strategy.md](ci-cd-strategy.md) covers the two separate pipelines; [dotnet-aspire.md](../architecture/dotnet-aspire.md) covers how the Aspire AppHost still orchestrates both for local dev despite the split.

**Azure Pipelines remains the CI/CD engine** (see [ci-cd-strategy.md](ci-cd-strategy.md)'s existing "Azure Pipelines over GitHub Actions" decision) — that's a CI/CD *tool* choice, independent of GitHub being the *source hosting* platform. Azure Pipelines connects to each GitHub repo via its native GitHub App integration; nothing about the earlier CI/CD tool decision needs to change. Azure Pipelines also runs the **PR validation** (build + unit tests) that branch protection requires before merge, so there is one CI engine; see [branch-protection-and-approvals.md](branch-protection-and-approvals.md). The earlier idea of a parallel GitHub Actions workflow was dropped ([github-actions-ci.md](github-actions-ci.md)).

## `.editorconfig` (each repo's root)

Each repo gets its own `.editorconfig` — split by language now that the stacks aren't sharing a root, not one shared file with sections neither repo fully uses.

```ini
# colorly-api/.editorconfig
root = true

[*]
charset = utf-8
end_of_line = lf
insert_final_newline = true
trim_trailing_whitespace = true
indent_style = space

[*.cs]
indent_size = 4
csharp_new_line_before_open_brace = all
dotnet_style_qualification_for_field = false:suggestion
csharp_style_var_for_built_in_types = true:suggestion
dotnet_diagnostic.CS8600.severity = warning   # nullable warnings as warnings, not silent
dotnet_diagnostic.CS8602.severity = warning

[*.sql]
indent_size = 4
```

```ini
# colorly-web/.editorconfig
root = true

[*]
charset = utf-8
end_of_line = lf
insert_final_newline = true
trim_trailing_whitespace = true
indent_style = space

[*.{ts,tsx}]
indent_size = 2
quote_type = single
```

Full nullable-reference-type enforcement on the API side matters specifically because [backend-architecture.md](../architecture/backend-architecture.md)'s handlers pass DTOs across a lot of boundaries — catching a missed null check at compile time beats finding it in the color-match endpoint at runtime.

## Central Package Management (`Directory.Packages.props`, `colorly-api` root)

Every `.csproj` in `colorly-api` references packages **without** a version attribute; all versions are pinned in one file. This matters once there's an API project, a Functions project, and multiple test projects ([../testing/testing-strategy.md](../testing/testing-strategy.md)) all in the same repo — without CPM, `Dapper` or `Azure.Messaging.ServiceBus` drifting to different versions across projects is a real, easy-to-miss failure mode. `colorly-web` has no equivalent file — npm's own `package.json`/lockfile already centrally pins versions for a single Node project, which is all that repo contains.

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Dapper" Version="2.1.35" />
    <PackageVersion Include="Azure.Messaging.ServiceBus" Version="7.20.1" />
    <PackageVersion Include="FluentValidation" Version="12.0.0" />
    <PackageVersion Include="FluentValidation" Version="11.10.0" />
    <PackageVersion Include="FluentValidation.DependencyInjectionExtensions" Version="11.10.0" />
    <PackageVersion Include="Microsoft.Extensions.Http.Resilience" Version="9.0.0" />
    <PackageVersion Include="Microsoft.Identity.Web" Version="3.5.1" />
    <PackageVersion Include="Azure.Messaging.ServiceBus" Version="7.18.2" />
    <PackageVersion Include="Microsoft.Azure.SignalR" Version="1.28.0" />
    <PackageVersion Include="Microsoft.FeatureManagement.AspNetCore" Version="4.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Configuration.AzureAppConfiguration" Version="8.0.0" />
    <PackageVersion Include="Azure.Identity" Version="1.17.2" />                                      <!-- DefaultAzureCredential: Managed Identity in Azure; az login on a laptop, only when opted in -->
    <PackageVersion Include="Azure.Extensions.AspNetCore.Configuration.Secrets" Version="1.4.0" />   <!-- AddAzureKeyVault — see docs/infrastructure/secrets-management.md -->
    <PackageVersion Include="Scalar.AspNetCore" Version="1.2.74" />
    <PackageVersion Include="Asp.Versioning.Http" Version="8.1.0" />
    <PackageVersion Include="Asp.Versioning.Mvc.ApiExplorer" Version="8.1.0" />
    <PackageVersion Include="Meilisearch" Version="0.21.0" />
    <PackageVersion Include="Azure.AI.DocumentIntelligence" Version="1.0.0" />   <!-- Existences OCR (prebuilt-read) — verify the latest GA version -->
    <PackageVersion Include="Azure.Storage.Blobs" Version="12.22.2" />
    <PackageVersion Include="SixLabors.ImageSharp" Version="3.1.5" />
    <PackageVersion Include="Serilog.AspNetCore" Version="8.0.3" />
    <PackageVersion Include="Serilog.Sinks.Seq" Version="8.0.0" />
    <PackageVersion Include="OpenTelemetry.Extensions.Hosting" Version="1.9.0" />
    <PackageVersion Include="Azure.Monitor.OpenTelemetry.AspNetCore" Version="1.2.0" />
    <PackageVersion Include="xunit" Version="2.9.2" />
    <PackageVersion Include="Moq" Version="4.20.72" />
    <PackageVersion Include="Testcontainers.MsSql" Version="4.0.0" />
    <PackageVersion Include="Testcontainers.Redis" Version="4.0.0" />
    <PackageVersion Include="NetArchTest.Rules" Version="1.3.2" />
    <PackageVersion Include="Microsoft.Extensions.TimeProvider.Testing" Version="9.0.0" />
  </ItemGroup>
</Project>
```

Each `.csproj` then just does `<PackageReference Include="Dapper" />` — no version. Flyway itself is a CLI/Docker tool, not a NuGet package, so it isn't in this list — see [../database/migration-strategy.md](../database/migration-strategy.md).

## Repository layout

Two repos, two roots — no shared `src/` or `scripts/` spanning both.

```
colorly-api/
  CLAUDE.md                    # backend/DB conventions — see below
  README.md
  .editorconfig
  .gitignore
  .github/
    CODEOWNERS                  # Admin owns azure-pipelines/, infra/, database/ — see docs/devops/branch-protection-and-approvals.md
    pull_request_template.md
  azure-pipelines/
    variables.yml               # versionPrefix (MAJOR.MINOR) — see docs/devops/versioning.md
    ci.yml                      # PR validation: build + unit tests (required check)
    cd.yml                      # merge to main: versioned build → dev → approval → prod
    infra-plan.yml              # terraform plan on PRs touching infra/**
  Directory.Packages.props     # Central Package Management, above
  Colorly.Api/      # see docs/architecture/backend-architecture.md for everything under here
    Features/
    Common/
    ServiceDefaults/
    Program.cs
  Colorly.Functions/  # Azure Functions queue consumers — see docs/architecture/messaging.md
  Colorly.AppHost/  # .NET Aspire orchestrator — see docs/architecture/dotnet-aspire.md
  docs/                        # design docs for both repos
  database/                    # Flyway migrations/repeatable — see docs/database/migration-strategy.md
  infra/
    terraform/                 # see docs/infrastructure/terraform-strategy.md
  tests/
    Colorly.Api.Tests/                 # unit + architecture (NetArchTest) — see docs/testing/testing-strategy.md
    Colorly.Api.IntegrationTests/      # Testcontainers-backed
  .claude/
    rules/                     # directory-scoped rules — see docs/claude-code/claude-code-setup.md
    skills/
    agents/
  scripts/
    build.sh                   # dotnet build
    test.sh                    # dotnet test (Colorly.Api.Tests, Colorly.Api.IntegrationTests)
    migrate.sh                 # flyway validate + migrate against local Aspire SQL container
    health-gate.sh             # retries /health/ready after a deploy
    version-check.sh           # confirms /version equals the deployed build number
    read-speed-check.sh        # fails a deploy when a catalog read errors or takes over 3 s
```

```
colorly-web/
  CLAUDE.md                    # frontend conventions — see below
  README.md
  .editorconfig
  .gitignore
  .github/
    CODEOWNERS
    pull_request_template.md
  azure-pipelines/
    variables.yml               # versionPrefix (MAJOR.MINOR)
    ci.yml                      # PR validation: lint, typecheck, unit tests, build (required check)
    cd.yml                      # merge to main: versioned build → dev (App Service) → E2E → approval → prod (App Service)
  .claude/
    rules/
    skills/
  scripts/
    build.sh                   # npm run build
    test.sh                    # npm run test + Playwright
    health-gate.sh             # retries a URL after a deploy (smoke check)
    version-check.sh           # confirms /version.json equals the deployed build number
  # everything under src/, e2e/, messages/, etc. — full tree already specified in
  # colorly-web/docs/folder-structure.md, not repeated here
```

`e2e/` (Playwright) lives in the **web** repo, not the api repo — it drives a real browser against both a deployed frontend and backend, and it's the frontend repo's own CI that needs a full-journey gate before a production web deploy goes live; see [ci-cd-strategy.md](ci-cd-strategy.md#pipeline-definitions-separate-pr-validation-from-deployment) for how a backend-only change still triggers it (the api CD pipeline's dev deploy triggers the web CD pipeline's E2E stage).

No `docker-compose.yml` in the api repo — the .NET Aspire AppHost (`Colorly.AppHost/`) is the local-orchestration layer for this project and already supersedes it; see [../architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md). Adding both would mean two competing sources of truth for "what runs locally and how it's wired together."

## `CLAUDE.md` files

One root `CLAUDE.md` per repo, not one shared file — each repo is single-stack now, which removes the original reason (avoiding one file mixing unrelated .NET and Next.js conventions) to nest per-area files under a shared root:

- **`colorly-api/CLAUDE.md`** — the technology decision table for everything backend/DB (one row per relevant pending item resolved in this doc set, each linking to its doc), code rules (CQRS slice shape, no mediator, Dapper-not-EF, Flyway conventions, CPM mandatory, test requirements), and a pointer to [docs/README.md](../README.md) as the full index.
- **`colorly-web/CLAUDE.md`** — the frontend-equivalent table (Next.js 16, shadcn/ui on Base UI + Tailwind CSS v4, TanStack Query + Zustand, Zod, React Hook Form — see [colorly-web/docs/](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs)), frontend-specific conventions (feature-folder shape, co-located tests), and the same pointer to [docs/README.md](../README.md).

Each repo also owns its own `.claude/` folder (rules, skills, agents, commands, hooks), committed alongside its `CLAUDE.md`. Nothing is shared or inherited between the two repos, and a `.claude/` in the parent planning folder is not read by either; see [../claude-code/claude-code-setup.md](../claude-code/claude-code-setup.md#parent-folder-claude--what-exists-today-and-what-to-do-with-it). Do not nest the repos inside a folder that has its own `CLAUDE.md`, because parent `CLAUDE.md` files are loaded into every session below them.

Each file points at its own repo's `docs/README.md` index and at the other repo's by its full GitHub address, and neither repeats the other's content. Which repo a document belongs in is the rule "Where docs live" in [../README.md](../README.md#where-docs-live); `scripts/check-docs.py` enforces the links.

See [../claude-code/claude-code-setup.md](../claude-code/claude-code-setup.md) for how `CLAUDE.md` fits alongside skills, agents, hooks, and memory in each repo.
