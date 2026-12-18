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

## docs/ subfolders

| Folder | Contents |
|---|---|
| [architecture/](architecture/) | [backend-architecture.md](architecture/backend-architecture.md) (CQRS + Vertical Slice, no mediator, Result pattern, layer mapping), [dotnet-aspire.md](architecture/dotnet-aspire.md), [messaging.md](architecture/messaging.md) (Service Bus + Functions), [resiliency.md](architecture/resiliency.md) (Polly), [feature-flags.md](architecture/feature-flags.md) (Azure App Configuration), [api-gateway.md](architecture/api-gateway.md) (considered, not adopted — YARP vs Ocelot), [caching-strategy.md](architecture/caching-strategy.md) (Redis / IDistributedCache), [rate-limiting-and-cors.md](architecture/rate-limiting-and-cors.md), [search-strategy.md](architecture/search-strategy.md) (Meilisearch paint search), [user-avatar-storage.md](architecture/user-avatar-storage.md) (Azure Blob Storage profile photos), [existences.md](architecture/existences.md) (Existences: owned paints, barcode and brand-code scanning, Document Intelligence OCR), [foundry-vision-analysis.md](architecture/foundry-vision-analysis.md) (Foundry models for label reading and color: analysis and recommendation) |
| [database/](database/) | [migration-strategy.md](database/migration-strategy.md) (Flyway), [schema.md](database/schema.md) (ERD + DDL) |
| [infrastructure/](infrastructure/) | [terraform-strategy.md](infrastructure/terraform-strategy.md), [secrets-management.md](infrastructure/secrets-management.md) (Azure Key Vault in deployed environments; .NET User Secrets locally) |
| [api/](api/) | [api-contract.md](api/api-contract.md) (OpenAPI spec), [openapi-tooling.md](api/openapi-tooling.md) (Scalar) |
| [auth/](auth/) | [authentication-strategy.md](auth/authentication-strategy.md) (Microsoft Entra External ID) |
| [observability/](observability/) | [telemetry-strategy.md](observability/telemetry-strategy.md) (Seq + OpenTelemetry), [database-telemetry.md](observability/database-telemetry.md) (Query Store), [health-checks.md](observability/health-checks.md) (liveness/readiness) |
| [testing/](testing/) | [testing-strategy.md](testing/testing-strategy.md) (xUnit, Vitest, Playwright, NetArchTest architectural tests) |
| [frontend/](frontend/) | [nextjs-framework.md](frontend/nextjs-framework.md) (Next.js 16, CSP), [ui-styling-strategy.md](frontend/ui-styling-strategy.md) (shadcn/ui on Base UI + Tailwind CSS v4), [state-management-strategy.md](frontend/state-management-strategy.md) (TanStack Query + Zustand), [validation-strategy.md](frontend/validation-strategy.md) (Zod), [forms-strategy.md](frontend/forms-strategy.md) (React Hook Form), [folder-structure.md](frontend/folder-structure.md) (incl. loading states, env vars), [unit-testing-strategy.md](frontend/unit-testing-strategy.md) (Vitest), [feature-flags-consumption.md](frontend/feature-flags-consumption.md), [onboarding-strategy.md](frontend/onboarding-strategy.md) (NextStep app tour), [error-handling-strategy.md](frontend/error-handling-strategy.md) (PrimeReact Toast + error boundaries), [seo-metadata-strategy.md](frontend/seo-metadata-strategy.md), [camera-color-extraction.md](frontend/camera-color-extraction.md) (Canvas API, not OpenCV.js/Azure AI), [mobile-pwa-strategy.md](frontend/mobile-pwa-strategy.md), [realtime-signalr.md](frontend/realtime-signalr.md), [token-refresh-strategy.md](frontend/token-refresh-strategy.md) (next-auth + Entra External ID refresh-token implementation), [mvp-mockup-spec.md](frontend/mvp-mockup-spec.md) (screen-by-screen wireframe spec for Figma handoff) |
| [devops/](devops/) | [ci-cd-strategy.md](devops/ci-cd-strategy.md) (Azure Pipelines: PR validation + deploy), [azure-dev-resources.md](devops/azure-dev-resources.md) (what exists in Azure `dev` before Terraform, and how it was made), [branch-protection-and-approvals.md](devops/branch-protection-and-approvals.md) (protected `main`, required PR checks, Admin approval for Production), [versioning.md](devops/versioning.md) (build versions), [github-actions-ci.md](devops/github-actions-ci.md) (superseded), [dev-environment-standards.md](devops/dev-environment-standards.md) (.editorconfig, CPM, CLAUDE.md), [ide-setup-macos.md](devops/ide-setup-macos.md) (running the project on Mac), [environments.md](devops/environments.md) (Development + Production only, why no Stage), [hosting-and-domain.md](devops/hosting-and-domain.md) (everything on Azure, GoDaddy DNS steps) |
| [local-setup/](local-setup/) | [local-development-platforms.md](local-setup/local-development-platforms.md) (what runs locally on a MacBook via Docker/Aspire vs. what runs in the shared Azure `dev` environment, Apple Silicon notes, run profiles) |
| [claude-code/](claude-code/) | [claude-code-setup.md](claude-code/claude-code-setup.md) (per-repo `.claude/` setup, skills, agents, hooks, memory, MCP, .NET 10 / C# 14 and web stack-currency rules) |
| [i18n/](frontend/i18n/) | [localization-strategy.md](frontend/i18n/localization-strategy.md) (English + Spanish, `next-intl` + ASP.NET Core localization) |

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
| Admin | [admin.md](workflows/admin.md) · [database-seeding.md](workflows/database-seeding.md) |

## Root

> **One `.claude/` per repo.** `colorly-api` and `colorly-web` each own their `CLAUDE.md` and `.claude/` (rules, skills, agents, commands, hooks), committed with that repo. The `color/` planning folder's own `.claude/` applies only when Claude is launched there, and is not inherited by either app repo. Don't add a `color/CLAUDE.md`. Details and the current scan: [claude-code/claude-code-setup.md](claude-code/claude-code-setup.md#parent-folder-claude--what-exists-today-and-what-to-do-with-it).


`CLAUDE.md` — now two files, not one, per the repository split: `colorly-api/CLAUDE.md` and `colorly-web/CLAUDE.md`, each planned and specified in [devops/dev-environment-standards.md](devops/dev-environment-standards.md#claudemd-files). Neither lives in this docs/planning repo (this repo isn't `-api` or `-web`); this `docs/` tree is what each app repo's `CLAUDE.md` points back to as its full reference index.
