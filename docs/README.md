# Documentation Index

Full technical design docs for **Colorly**, a paint recipe manager and brand-equivalency app (personal, not social: recipes are private, and there are no community features — see pendings #49). Start at [general/colorly_mvp.md](general/colorly_mvp.md) for the executive overview, [general/pendings.md](general/pendings.md) to see how each open question was resolved and where, or [general/mvp-gaps.md](general/mvp-gaps.md) for what's still *un*resolved — an audited list of missing decisions across FE/BE/DB, by severity.

**Implementation starts with the local environment and setup** (no Azure needed): [local-setup/local-development-platforms.md](local-setup/local-development-platforms.md#0-implementation-order-local-environment-first).

## Structure

```
docs/                this folder — everything lives under it
docs/general/        executive overview, roadmap, pendings tracker, gap audit
docs/<concern>/      technical design docs, one subfolder per concern (table below)
docs/diagrams/       standalone C4 + ERD + infrastructure Mermaid diagrams
docs/workflows/      standalone end-to-end sequence diagrams
```

Links between docs are relative to each file's own folder; after moving a file, re-check them.

## Where docs live

A document lives in the repo of the code it describes. Two repos, two doc folders:

| Repo | Folder | What goes there |
|---|---|---|
| `colorly-web` | [`docs/`](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/README.md) | The web app: framework, UI and styling (shadcn/ui, tokens), components, state, forms, i18n, PWA, error handling, web testing, the Figma mockup spec |
| `colorly-api` | `docs/` (this folder) | The API, database, infrastructure, DevOps, observability, and decisions or workflows for the product as a whole (auth, MVP scope, the workflow of each app section) |

1. **A doc about the web app is never added here**, and a doc about the API, database or infrastructure never goes in `colorly-web`. Past mistake: every web doc, shadcn/ui included, was written in this folder because the design docs were first written in one place.
2. **A change that touches both gets one doc in each repo**, each describing its own side and linking to the other (for example an endpoint: its contract here, its screen in `colorly-web/docs`).
3. **Links across repos are full `https://github.com/TheIncredibleIllmo/...` addresses**, never `../../colorly-web/...`: a path out of the repo works on one laptop and is broken on GitHub. Links inside a repo stay relative.
4. **Not sure?** Ask which repo you would open to change the thing the doc describes.

`./scripts/check-docs.py` (run by `./scripts/build.sh`, so by CI and before a commit) fails on a broken relative link, a relative link that leaves the repo, and a `docs/frontend/` folder.

## docs/ subfolders

| Folder | Contents |
|---|---|
| [architecture/](architecture) | [backend-architecture.md](architecture/backend-architecture.md) (CQRS + Vertical Slice, no mediator, Result pattern, layer mapping), [dotnet-aspire.md](architecture/dotnet-aspire.md), [messaging.md](architecture/messaging.md) (Service Bus + Functions), [resiliency.md](architecture/resiliency.md) (Polly), [feature-flags.md](architecture/feature-flags.md) (Azure App Configuration), [api-gateway.md](architecture/api-gateway.md) (considered, not adopted — YARP vs Ocelot), [caching-strategy.md](architecture/caching-strategy.md) (Redis / IDistributedCache), [rate-limiting-and-cors.md](architecture/rate-limiting-and-cors.md), [search-strategy.md](architecture/search-strategy.md) (Meilisearch paint search), [user-avatar-storage.md](architecture/user-avatar-storage.md) (Azure Blob Storage profile photos), [existences.md](architecture/existences.md) (Existences: owned paints, barcode and brand-code scanning, Document Intelligence OCR), [foundry-vision-analysis.md](architecture/foundry-vision-analysis.md) (Foundry models for label reading and color: analysis and recommendation) |
| [database/](database) | [migration-strategy.md](database/migration-strategy.md) (Flyway), [schema.md](database/schema.md) (ERD + DDL) |
| [infrastructure/](infrastructure) | [terraform-strategy.md](infrastructure/terraform-strategy.md), [secrets-management.md](infrastructure/secrets-management.md) (Azure Key Vault in deployed environments; .NET User Secrets locally) |
| [api/](api) | [api-contract.md](api/api-contract.md) (OpenAPI spec), [openapi-tooling.md](api/openapi-tooling.md) (Scalar) |
| [auth/](auth) | [authentication-strategy.md](auth/authentication-strategy.md) (Microsoft Entra External ID) |
| [observability/](observability) | [telemetry-strategy.md](observability/telemetry-strategy.md) (Seq + OpenTelemetry), [database-telemetry.md](observability/database-telemetry.md) (Query Store), [health-checks.md](observability/health-checks.md) (liveness/readiness) |
| [testing/](testing) | [testing-strategy.md](testing/testing-strategy.md) (xUnit, Vitest, Playwright, NetArchTest architectural tests) |
| web app docs | In the `colorly-web` repo: [docs/README.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/README.md) indexes the framework, UI and styling (shadcn/ui), state, forms, validation, i18n, PWA, onboarding, error handling, testing and the Figma mockup spec |
| [devops/](devops) | [ci-cd-strategy.md](devops/ci-cd-strategy.md) (Azure Pipelines: PR validation + deploy), [azure-dev-resources.md](devops/azure-dev-resources.md) (what exists in Azure `dev` before Terraform, and how it was made), [branch-protection-and-approvals.md](devops/branch-protection-and-approvals.md) (protected `main`, required PR checks, Admin approval for Production), [versioning.md](devops/versioning.md) (build versions), [github-actions-ci.md](devops/github-actions-ci.md) (superseded), [dev-environment-standards.md](devops/dev-environment-standards.md) (.editorconfig, CPM, CLAUDE.md), [ide-setup-macos.md](devops/ide-setup-macos.md) (running the project on Mac), [environments.md](devops/environments.md) (Development + Production only, why no Stage), [hosting-and-domain.md](devops/hosting-and-domain.md) (everything on Azure, GoDaddy DNS steps) |
| [local-setup/](local-setup) | [local-development-platforms.md](local-setup/local-development-platforms.md) (what runs locally on a MacBook via Docker/Aspire vs. what runs in the shared Azure `dev` environment, Apple Silicon notes, run profiles) |
| [claude-code/](claude-code) | [claude-code-setup.md](claude-code/claude-code-setup.md) (per-repo `.claude/` setup, skills, agents, hooks, memory, MCP, .NET 10 / C# 14 and web stack-currency rules) |

## diagrams/

[system-context.md](diagrams/system-context.md) · [container-diagram.md](diagrams/container-diagram.md) · [component-diagram.md](diagrams/component-diagram.md) · [entity-relationship.md](diagrams/entity-relationship.md) · [azure-infrastructure.md](diagrams/azure-infrastructure.md)

## workflows/

One per app section. Each says what is built today.

| Section | Workflow |
|---|---|
| Sign-in and account | [sign-in-and-account.md](workflows/sign-in-and-account.md) |
| Explore (brands, categories, paints, filters, open a paint) | [explore.md](workflows/explore.md) |
| Match (equivalent paints from an image) | [camera-color-match.md](workflows/camera-color-match.md) |
| Recipes | [recipes.md](workflows/recipes.md) · [recipe-brand-conversion.md](workflows/recipe-brand-conversion.md) |
| Existences | [scan-to-existences.md](workflows/scan-to-existences.md) |
| Favorites | [favorites.md](workflows/favorites.md) |
| Shopping list and low stock | [shopping-list.md](workflows/shopping-list.md) |
| Painting projects | [projects.md](workflows/projects.md) |
| Harmonies and mixes from your own paints | [color-ideas.md](workflows/color-ideas.md) |
| Admin | [admin.md](workflows/admin.md) · [database-seeding.md](workflows/database-seeding.md) |
| Working with Claude and Antigravity | [agent-orchestration.md](workflows/agent-orchestration.md) |

## Root

> **One `.claude/` per repo.** `colorly-api` and `colorly-web` each own their `CLAUDE.md` and `.claude/` (rules, skills, agents, commands, hooks), committed with that repo. The `color/` planning folder's own `.claude/` applies only when Claude is launched there, and is not inherited by either app repo. Don't add a `color/CLAUDE.md`. Details and the current scan: [claude-code/claude-code-setup.md](claude-code/claude-code-setup.md#parent-folder-claude--what-exists-today-and-what-to-do-with-it).


`CLAUDE.md` — now two files, not one, per the repository split: `colorly-api/CLAUDE.md` and `colorly-web/CLAUDE.md`, each planned and specified in [devops/dev-environment-standards.md](devops/dev-environment-standards.md#claudemd-files). Neither lives in this docs/planning repo (this repo isn't `-api` or `-web`); this `docs/` tree is what each app repo's `CLAUDE.md` points back to as its full reference index.
