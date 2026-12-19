# Running the Project on macOS

Resolves pendings #25 (documentation for running the project via an IDE on Mac).

## Correction on "Visual Studio on Mac" first

Worth flagging before documenting anything: **Visual Studio (the full Windows IDE) has never run on macOS**, and **Visual Studio for Mac** — a separate, related product — was discontinued by Microsoft, with support ending August 31, 2024. Neither is installable on a Mac today. This isn't a blocker, though — the .NET SDK, .NET Aspire, and every tool this project uses are fully cross-platform; it's specifically the "Visual Studio" IDE shell that's Windows-only. Below is the practical equivalent setup, including the workspace-based approach you were already thinking of.

## Recommended: Visual Studio Code + C# Dev Kit

| | |
|---|---|
| **Cost** | Free |
| **Why this over Rider** | Official Microsoft tooling, same team that builds .NET itself; zero license cost fits the project's general bias toward free/managed-service tooling (same reasoning as picking Entra External ID over a paid option, see [../auth/authentication-strategy.md](../auth/authentication-strategy.md)) |
| **What it gives you** | Solution/project explorer, integrated debugger, test explorer (xUnit), IntelliSense, and — via the **C# Dev Kit**'s Aspire integration — a "Run AppHost" launch option that starts the whole .NET Aspire-orchestrated stack ([dotnet-aspire.md](../architecture/dotnet-aspire.md)) with F5, plus the Aspire dashboard opening automatically |

### Alternative: JetBrains Rider

The closest thing to a literal "Visual Studio-like" full IDE experience on macOS — mature solution explorer, refactoring tools, and (historically) the most complete third-party .NET Aspire support of any IDE. Not free for commercial use (JetBrains does offer free non-commercial licenses). Worth it if the team wants the most polished day-to-day .NET experience and budget allows; otherwise VS Code + C# Dev Kit covers everything this project needs at no cost. Nothing in this repo assumes one or the other — either works against the same `dotnet`/Aspire CLI underneath.

## Prerequisites

```
.NET 10 SDK           — 10.0.400 or newer: global.json pins it, and C# Dev Kit 11.x refuses an older SDK
                         ("C# Doctor" reports it, and IntelliSense loses the analyzers). brew install --cask dotnet-sdk@10
                         (or the official installer). Without admin rights: dotnet-install.sh --version <x> --install-dir ~/.dotnet,
                         then set "dotnet.projectSdkPath" to ~/.dotnet/dotnet in your user settings (not in the repo) and reload the window
Node.js 20+           — brew install node  (for the Next.js frontend, i.e. only needed if colorlyb-web is also cloned — see below)
Docker Desktop        — required: Aspire's SQL Server, Redis, Service Bus emulator, and Seq
                         resources all run as containers (see docs/architecture/dotnet-aspire.md).
                         Also required for functional tests: Testcontainers starts SQL Server and Redis
                         containers for Colorlyb.Api.IntegrationTests (see docs/testing/testing-strategy.md)
Azure CLI             — brew install azure-cli  (OPTIONAL: only for Azure-backed features or reading the dev Key Vault;
                         the app starts without it — see docs/infrastructure/secrets-management.md)
GitHub CLI (gh)       — brew install gh  (both repos live on GitHub — see docs/devops/dev-environment-standards.md)
```

**Apple Silicon (M-series) note**: there is no native ARM64 image for `mcr.microsoft.com/mssql/server`, which is what Aspire's `AddSqlServer()` uses. It runs under x86 emulation, so enable **Docker Desktop → Settings → General → "Use Rosetta for x86_64/amd64 emulation on Apple Silicon"**; it works, but it is measurably slower to start and query than on Intel Macs or in the cloud. **Do not switch to `azure-sql-edge`:** that product was retired on 2025-09-30 (an earlier version of this doc recommended it). If local SQL Server becomes too slow or unreliable, point the AppHost at a shared Azure SQL Basic database in the dev environment instead. Full per-platform inventory, memory guidance and run profiles: [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md).

## Cloning: two repos, side by side

**Not a monorepo** — `colorlyb-api` (backend, database, infra) and `colorlyb-web` (frontend) are two separate GitHub repos, per [dev-environment-standards.md](dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo). Clone both as siblings on disk — this exact layout is what [dotnet-aspire.md](../architecture/dotnet-aspire.md#cross-repo-local-dev)'s AppHost path default assumes:

```bash
mkdir ~/dev && cd ~/dev
gh repo clone your-org/colorlyb-api
gh repo clone your-org/colorlyb-web
```

A backend-only contributor can stop here and skip Node entirely; a frontend-only contributor can skip cloning the api repo and just run `npm run dev` against the shared dev API URL instead of a local Aspire stack.

## Opening the project: a VS Code multi-root workspace

Even across two repos, a single VS Code window with each repo registered as its own workspace root still beats opening two separate windows — each root keeps its own linting/formatting rules, so the C# and TypeScript tooling never fight over settings. VS Code multi-root workspaces don't require the folders to share a parent git repo; referencing two independent sibling checkouts by relative path works the same as it would for two folders of one repo.

`colorlyb.code-workspace` — kept in the folder that holds both repos:

```json
{
  "folders": [
    { "name": "api", "path": "colorlyb-api" },
    { "name": "web", "path": "colorlyb-web" }
  ],
  "settings": {
    "editor.formatOnSave": true,
    "[csharp]": { "editor.defaultFormatter": "ms-dotnettools.csdevkit" },
    "[typescript][typescriptreact]": { "editor.defaultFormatter": "esbenp.prettier-vscode" }
  },
  "extensions": {
    "recommendations": [
      "ms-dotnettools.csdevkit",
      "ms-dotnettools.csharp",
      "ms-dotnettools.vscode-dotnet-runtime",
      "esbenp.prettier-vscode",
      "dbaeumer.vscode-eslint",
      "ms-mssql.mssql",
      "ms-azuretools.vscode-azureresourcegroups",
      "hashicorp.terraform",
      "redhat.vscode-yaml"
    ]
  }
}
```

Open it with `code colorlyb.code-workspace` (or "File → Open Workspace from File..."). Team members get prompted to install the recommended extensions on first open. A contributor who only ever touches one repo doesn't need this file at all — opening that repo's folder directly in VS Code works fine on its own; the workspace file is purely a convenience for whoever's touching both sides of a change.

## Running the stack

F5 (or `dotnet run --project Colorlyb.AppHost`, from within `colorlyb-api`) starts the .NET Aspire AppHost, which starts the API, SQL Server/Redis/Service Bus containers, Seq, **and** the Next.js frontend from the sibling `colorlyb-web` checkout (see [dotnet-aspire.md](../architecture/dotnet-aspire.md)) — one command still starts the whole stack, as long as both repos are cloned per the layout above. This is unchanged by which IDE opens the workspace, since Aspire orchestration lives in `dotnet` tooling, not IDE-specific project files. The Aspire dashboard (`http://localhost:15888`) opens automatically and is the same debugging surface regardless of OS.

For frontend-only iteration, run `npm run dev` from `colorlyb-web` directly — no need to clone the api repo or start the whole Aspire stack to iterate on a component in isolation, only when the change needs the real backend/database.

## Debugging

- **Backend**: set breakpoints in any `Features/{Area}/{UseCase}.cs` slice ([backend-architecture.md](../architecture/backend-architecture.md)); C# Dev Kit attaches automatically when launching via the Aspire AppHost configuration.
- **Frontend**: VS Code's built-in JavaScript debugger attaches to the Next.js dev server; `colorlyb-web/.vscode/launch.json` (checked into that repo) configures this so it works out of the box, independent of whether the api repo is even cloned.
- **SQL**: the `ms-mssql.mssql` extension connects directly to the Aspire-provisioned local SQL Server container for ad-hoc query debugging of stored procedures — no need to open a separate database client for quick checks, though Azure Data Studio remains available for deeper work (see the original doc's "Data Tools" line).

## Local configuration and secrets

When you press F5 in C# Dev Kit (or run the AppHost), the API builds its configuration from three places:

1. **`appsettings.json`** — shared non-sensitive configuration, including feature flags (`FeatureManagement` section). Nothing is read from Azure App Configuration locally; see [../architecture/feature-flags.md](../architecture/feature-flags.md#local-development).
2. **Aspire** — connection strings for the local containers (SQL/Redis/Service Bus emulator/Azurite — see [dotnet-aspire.md](../architecture/dotnet-aspire.md)).
3. **.NET User Secrets** — secrets, only for the Azure-backed feature you're working on. Right-click `Colorlyb.Api` → **Manage User Secrets** (C# Dev Kit), or `dotnet user-secrets set`.

Nothing in Azure is needed to start. The dev Key Vault is opt-in: set `KeyVaultUri` and run `az login`. The VS Code **Azure Resources** extension is useful for browsing Azure resources, but on an unmanaged Mac its sign-in doesn't authenticate the running .NET app. Details: [../infrastructure/secrets-management.md](../infrastructure/secrets-management.md).

Real Azure services in the shared `dev` environment (Entra, and optionally SignalR, Application Insights and Document Intelligence) are set up when you work on them: [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md).
