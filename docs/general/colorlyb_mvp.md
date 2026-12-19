# Colorlyb: Paint Recipe Manager & Brand Equivalency Engine - MVP Overview

Full technical doc index: [docs/README.md](../README.md). Open items and how each was resolved: [pendings.md](pendings.md). This doc stays the high-level executive overview — implementation detail for each area lives in its own file under `docs/`, linked inline below.

## Executive Summary

**Colorlyb** is a cross-platform paint recipe manager designed to solve a critical pain point for miniature painters: the inability to quickly find paint equivalents across brands and recreate custom recipes when switching between product lines.

**Target Users:** Warhammer 40K hobbyists, commission painters, tabletop gaming communities

**MVP Scope:**
- Browse 500+ paints (Vallejo, AK, Monument, Citadel, Green Stuff World)
- Create and save custom paint recipes
- Find brand equivalencies with perceptual accuracy (ΔE < 5)
- Real-time paint swatch matching via camera
- **Existences**: the paints you own, added by scanning a pot's barcode or printed brand code with the phone camera (see [docs/architecture/existences.md](../architecture/existences.md))
- Favorite paints, to find the paints you use again quickly
- **No community features**: recipes are private to their owner; no comments, sharing, following or public recipe browse (removed in [pendings.md](pendings.md) #49)
- Installable, phone-usable PWA (see [colorlyb-web/docs/mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md))
- English (default) + Spanish localization (see [colorlyb-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/i18n/localization-strategy.md))

**Timeline:** 8-10 weeks
**Team:** 1 Full-stack .NET dev + 1 React/NextJS dev (or 1 full-stack developer)

---

## Technology Stack

### Frontend

```
Framework:        NextJS 16 (App Router, Turbopack, React 19) — see colorlyb-web/docs/nextjs-framework.md
Language:         TypeScript
Styling:          PrimeReact v9 + PrimeFlex, user-toggleable light/dark theme — see colorlyb-web/docs/ui-styling-strategy.md
State:            Zustand + TanStack Query (React Query) — see colorlyb-web/docs/state-management-strategy.md
Validation:       Zod — see colorlyb-web/docs/validation-strategy.md
Forms:            React Hook Form — see colorlyb-web/docs/forms-strategy.md
Image Processing: Canvas API, native — no OpenCV.js (client-side color extraction; see colorlyb-web/docs/camera-color-extraction.md)
Barcode scanning: barcode-detector (native BarcodeDetector where available, ZXing WebAssembly on iPhone) — see docs/architecture/existences.md
Real-time:        SignalR client (@microsoft/signalr)
HTTP Client:      Axios, wrapped by TanStack Query (no separate SWR layer — see colorlyb-web/docs/state-management-strategy.md)
Testing:          Vitest + React Testing Library + Playwright (E2E) — see colorlyb-web/docs/unit-testing-strategy.md
Mobile:           Installable PWA (manifest + service worker)
i18n:             next-intl (English default + Spanish, URL-prefixed locales)
Feature flags:    Reads evaluated flags from the backend's /api/feature-flags via TanStack Query, no direct Azure App Configuration access from the browser — see colorlyb-web/docs/feature-flags-consumption.md
```

Details: [colorlyb-web/docs/nextjs-framework.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/nextjs-framework.md), [colorlyb-web/docs/ui-styling-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/ui-styling-strategy.md), [colorlyb-web/docs/state-management-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/state-management-strategy.md), [colorlyb-web/docs/validation-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/validation-strategy.md), [colorlyb-web/docs/forms-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/forms-strategy.md), [colorlyb-web/docs/folder-structure.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/folder-structure.md), [colorlyb-web/docs/unit-testing-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/unit-testing-strategy.md), [colorlyb-web/docs/feature-flags-consumption.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/feature-flags-consumption.md), [colorlyb-web/docs/onboarding-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/onboarding-strategy.md), [colorlyb-web/docs/mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md), [colorlyb-web/docs/realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/realtime-signalr.md), [docs/testing/testing-strategy.md](../testing/testing-strategy.md), [colorlyb-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/i18n/localization-strategy.md)

**Frontend Deployment:**
- **Azure App Service (Linux, Node)**, deployed from Azure Pipelines (Next.js `standalone` build) with Admin approval for Production; custom domain `www.<domain>` at GoDaddy with a free managed certificate. See [docs/devops/hosting-and-domain.md](../devops/hosting-and-domain.md)
- Alternatives: Azure Container Apps; Vercel (portable fallback)

---

### Backend

```
Runtime:         .NET 10 (LTS)
Framework:       ASP.NET Core Minimal APIs, CQRS without a mediator, organized as Vertical Slices
Language:        C#
API Style:       REST + OpenAPI (explicit per-endpoint typed schemas), docs via Scalar
API Versioning:  URL-segment (Asp.Versioning.Http), e.g. /api/v1/paints — see docs/api/api-contract.md#versioning
Async/Await:     Task-based (async all the way)
Local dev:       .NET Aspire (orchestrates API, SQL, Redis, Service Bus, Seq)
Async messaging: Azure Service Bus + Azure Functions
Real-time:       Azure SignalR Service
OCR:             Azure AI Document Intelligence (prebuilt-read) for printed paint brand codes — see docs/architecture/existences.md
Search:          Meilisearch (self-hosted on Azure Container Apps), via the official meilisearch-dotnet SDK — typo-tolerant paint search, replacing the SQL FULLTEXT index; see docs/architecture/search-strategy.md
Resiliency:      Microsoft.Extensions.Http.Resilience (Polly)
Time:            TimeProvider (.NET 8+ BCL), never DateTime.Now/UtcNow directly — DB timestamps stay GETUTCDATE()-generated; see docs/architecture/backend-architecture.md#time-inject-timeprovider-never-call-datetimenowdatetimeutcnow-directly
Logging:         Serilog → Seq
Traces/Metrics:  OpenTelemetry → Azure Monitor
Auth:            Microsoft Entra External ID
i18n:            Microsoft.Extensions.Localization (IStringLocalizer, English + Spanish resources)
Feature flags:   Azure App Configuration + Feature Management (IFeatureManager)
Testing:         xUnit + Moq + Testcontainers (integration)
```

Details: [docs/architecture/backend-architecture.md](../architecture/backend-architecture.md), [docs/architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md), [docs/architecture/messaging.md](../architecture/messaging.md), [docs/architecture/resiliency.md](../architecture/resiliency.md), [docs/architecture/feature-flags.md](../architecture/feature-flags.md), [docs/api/openapi-tooling.md](../api/openapi-tooling.md), [docs/auth/authentication-strategy.md](../auth/authentication-strategy.md), [docs/observability/telemetry-strategy.md](../observability/telemetry-strategy.md), [colorlyb-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/i18n/localization-strategy.md)

**Backend Deployment:**
- **Azure App Service** (Linux container, auto-scale)
- **Docker:** Multi-stage builds for optimization
- Provisioned entirely via Terraform: [docs/infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)

---

### Database

```
Primary DB:      SQL Server 2022 (Azure SQL Database)
Approach:        Stored Procedures (NOT Entity Framework Core)
Execution:       Dapper ORM (lightweight, SP-friendly)
Migrations:      Flyway (versioned schema + repeatable stored procs/views/functions)
DB Telemetry:    Query Store + Azure SQL Insights
Data Tools:      Azure Data Studio
```

Details: [docs/database/migration-strategy.md](../database/migration-strategy.md), [docs/database/schema.md](../database/schema.md), [docs/observability/database-telemetry.md](../observability/database-telemetry.md)

---

## SQL Server vs Entity Framework Core: Trade-Off Analysis

### Using SQL Server + Stored Procedures Approach

**ADVANTAGES:**

| Advantage | Why It Matters |
|-----------|---|
| **Performance** | Direct SQL execution, no ORM translation layer. Color matching queries (ΔE calculations) run 40-60% faster. Critical for real-time paint matching. |
| **Complex Logic in Database** | Color space conversions (RGB→LAB), perceptual distance calculations (ΔE2000, `fn_DeltaE2000`) are complex. SQL is better suited for mathematical operations on bulk data. |
| **Stored Procedure Reusability** | Procedures can be called from multiple handlers without code duplication. Centralized business logic. |
| **Easier Debugging** | Write/test SQL in Azure Data Studio, then call via Dapper. Direct SQL visibility. |
| **Lower Memory Footprint** | No entity tracking, lazy loading, or change detection. Stateless operations are fast. |
| **Optimized Query Plans** | SQL Server can cache execution plans. Query Store surfaces regressions automatically — see [docs/observability/database-telemetry.md](../observability/database-telemetry.md). |
| **Fine-grained Security** | Database-level permissions (GRANT/REVOKE on procedures). Auditing built-in. |

**DISADVANTAGES:**

| Disadvantage | Mitigation |
|---|---|
| **Migration Hell** | Schema changes require new SP versions or `CREATE OR ALTER PROCEDURE`. Flyway's versioned + repeatable split manages this explicitly — see [docs/database/migration-strategy.md](../database/migration-strategy.md). |
| **Reduced Type Safety** | No compile-time type checking on SQL. Dapper's typed `QueryAsync<T>` plus integration tests (see [docs/testing/testing-strategy.md](../testing/testing-strategy.md)) are the safety net instead. |
| **Development Velocity** | Writing SPs takes longer than LINQ. Need SQL knowledge; the `sql-migration-reviewer` agent ([docs/claude-code/claude-code-setup.md](../claude-code/claude-code-setup.md)) helps catch mistakes early. |
| **ORM Abstraction Loss** | Can't easily switch databases (SQL Server → PostgreSQL). Lock-in. Accept this trade-off. |
| **Testing Complexity** | SPs run in database. Integration tests use a real Testcontainers SQL Server instance, never a mock — see [docs/testing/testing-strategy.md](../testing/testing-strategy.md). |

**Recommendation:** **Use Stored Procedures for MVP.** Paint matching is compute-intensive; you'll feel the performance difference immediately. Once product-market fit is achieved, you can abstract SPs behind Dapper repositories for easier testing — see the "opt-in repository" note in [docs/architecture/backend-architecture.md](../architecture/backend-architecture.md).

---

## MVP Features

### Phase 1: Core (Weeks 1-4)

#### 1. **Paint Database & Explore**
- Display 500+ paints (Vallejo, AK, Monument, Citadel, Green Stuff World — now normalized `Brands` rows, not free text; see docs/database/schema.md#why-a-brands-table-not-a-free-text-column)
- **Explore**: brands, then a brand's categories (Vallejo's Model Color, Game Color, Xpress Color, Inks…), then its paints as a list like the Existences list — see docs/workflows/explore.md
- **Filters** (also on Favorites and Existences): search by name or brand code, color family, finish, available/discontinued, in my Existences, favorites, sort by code, name or color. Today a SQL `LIKE`; typo tolerance (Meilisearch — docs/architecture/search-strategy.md) comes later
- **Fast**: server cache, `ETag` and `Cache-Control` on the catalog reads — see docs/architecture/caching-strategy.md
- Display paint details: RGB hex, the brand's category (range, such as Model Color or Base), finish type, release year, discontinued status, and its **top 3 equivalencies in other brands** with a confidence % (see docs/database/schema.md#top-paint-equivalencies-a-view-capped-at-3)
- Paginated, DB/index-level (not app-level slicing) — see docs/database/schema.md#pagination
- **Tech:** GET `/api/explore/brands`, GET `/api/explore/brands/{id}` and GET `/api/paints` → `Features/Explore/` and `Features/Paints/SearchPaints.cs` → `ICatalogCache` → `sp_ListExploreBrands`, `sp_ListExploreCategories`, `sp_ListPaints`; GET `/api/paints/{id}` → `GetPaintDetailQueryHandler` → `sp_FindEquivalentPaints`

#### 2. **Color Matching (Camera)**
- User points phone at paint pot or color swatch
- App captures image → extracts dominant color (Canvas API — see [colorlyb-web/docs/camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/camera-color-extraction.md); Azure AI Vision was considered and ruled out, precision-incompatible with the ΔE < 5 requirement below)
- Sends RGB to backend → backend calculates LAB + ΔE
- Returns top 10 closest matches with confidence scores
- **Optional white-reference calibration**: point at white paper first to correct the camera's white balance and exposure (on the device, no new service)
- **Scan pot mode**: with the pot in hand, scan its barcode or code instead and get the paint's exact catalog color and equivalents — see colorlyb-web/docs/camera-color-extraction.md
- **Tech:** POST `/api/paints/match-color` → `MatchColorQueryHandler` → `sp_FindEquivalentPaints`
- Full flow: [workflows/camera-color-match.md](../workflows/camera-color-match.md)

#### 3. **Recipe Creation & Management**
- User creates custom recipe: "My Tyranid Flesh Mix"
- Add ingredients: Citadel Leadbelcher + Vallejo Thinner (ratios 0.7 / 0.3, which must sum to 1.0) — ingredient rows can be filtered by brand first (a `Brands`-backed dropdown, not a free-text guess) before picking the paint itself
- Save locally (browser cache) + sync to server
- View recipe ingredients (now shown with brand alongside name), notes, creation date
- Edit or delete (soft delete) your own recipe. Recipes are always private: only their owner (and an Admin, for support) can see them — see docs/database/schema.md#recipe-visibility-owner-only
- **Tech:** POST `/api/v1/recipes` → `CreateRecipeCommandHandler` → `sp_CreatePaintRecipe`; GET `/api/v1/recipes` (own list) → `ListMyRecipesQueryHandler` → `sp_ListUserRecipes`; PUT/DELETE `/api/v1/recipes/{id}` → `UpdateRecipeCommandHandler`/`DeleteRecipeCommandHandler`

#### 4. **Favorite Paints**
- Tap the heart on any paint (search results, paint detail, camera-match results) to add it to Favorites; tap again to remove it
- A Favorites tab in the main nav lists them, most recent first; a discontinued paint stays (with its tag), a paint removed from the catalog drops out
- Replaces the former "Recipe Browser & Search" (community recipes) and recipe favorites, both removed with the community features (pendings #49)
- **Tech:** PUT/DELETE `/api/v1/users/me/favorite-paints/{paintId}` → `sp_AddFavoritePaint`/`sp_RemoveFavoritePaint`; GET `/api/v1/users/me/favorite-paints` → `sp_ListFavoritePaints` — see docs/database/schema.md#favorite-paints

#### 10. **Existences (paint stock, filled by scanning)**
- A private list of the paints you own; each row shows a color swatch (HEX), name, brand and brand code, with favorite and remove icons on the right; a scan panel at the top opens the barcode scanner
- Add paints by scanning with the phone camera: the pot's **barcode** (decoded on the phone, instant), or the **brand's product code** printed on the label (one photo, read by OCR on the server), or by typing brand + code; also "Add to Existences" from any paint's detail
- Scanner is phone-only, like Match; desktop gets manual entry and a QR hand-off
- **Tech:** `GET /api/v1/paints/lookup`, `POST /api/v1/paints/identify` (Azure AI Document Intelligence), `GET`/`PUT`/`DELETE /api/v1/users/me/inventory` → `UserPaintInventory` — see [docs/architecture/existences.md](../architecture/existences.md) and [workflows/scan-to-existences.md](../workflows/scan-to-existences.md)
- **Depends on catalog data**: every paint needs its brand code and, for barcode scanning, its barcode in the catalog import (sourcing barcodes is an open item)

#### 5. **User Authentication**
- Sign up / Log in (MVP: email via Entra External ID; Phase 2: Google and Apple federation; GitHub dropped, see [auth/authentication-strategy.md](../auth/authentication-strategy.md))
- "My Recipes" list (own recipes only)
- Save favorite paints and preferred language
- Upload a profile photo (JPEG/PNG/WebP, 200x200-5MB, stored in Azure Blob Storage as 64x64/256x256 variants) — see docs/architecture/user-avatar-storage.md
- "Manage account" link (Account Settings) redirects to Entra External ID's own hosted profile page for email/name/password changes — the app never edits identity fields; it keeps only a read-only copy of the email, refreshed at sign-in, for Admin search and support; see docs/auth/authentication-strategy.md#what-this-app-owns-about-a-user-vs-what-entra-owns
- **Tech:** Microsoft Entra External ID, JWT tokens — see [docs/auth/authentication-strategy.md](../auth/authentication-strategy.md)

#### 9. **Localization (English + Spanish)**
- Entire app chrome (labels, buttons, validation/error messages) available in English (default) and Spanish
- Language switcher persists to the user's profile (`PreferredLocale`) when logged in, to a cookie otherwise
- Locale-prefixed URLs (`/en/...`, `/es/...`) so a link to the paint catalog renders in the intended language
- **Tech:** `next-intl` (frontend) + `IStringLocalizer` (backend) — see [colorlyb-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/i18n/localization-strategy.md)

---

### Phase 2: Advanced (Weeks 5-8, stretch goals)

#### 6. **Recipe Equivalency Converter**
- User selects recipe + target brand (picked from `GET /api/brands`, not a hardcoded list)
- App regenerates recipe with equivalent paints
- Example: "Citadel recipe → convert to Vallejo"
- Shows confidence score for each substitution
- **Tech:** GET `/api/recipes/{id}/convert?targetBrandId=2`
- Full flow: [workflows/recipe-brand-conversion.md](../workflows/recipe-brand-conversion.md)

#### 7. **Async conversion and Admin import progress**
- Recipe conversion can run as a queued background job (feature flag `RecipeConversion.AsyncViaQueue`); the user gets a toast when it's ready
- An Admin bulk-importing the paint catalog sees a live progress bar; a bad row doesn't stop the import, and the failed rows are listed with the reason
- **Tech:** Azure Service Bus + Azure Functions; completion and progress events pushed through Azure SignalR Service — see [colorlyb-web/docs/realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/realtime-signalr.md)

---

### NOT in MVP

- ❌ Airbrush/wet palette dilution (separate app #4)
- ❌ AR LoS validation (separate app #3)
- ❌ Video tutorials
- ❌ Community features — comments, notifications, public/shared recipes, community recipe browse, upvotes, following painters, recipe favorites (removed, see [pendings.md](pendings.md) #49)
- ❌ Advanced analytics (user heatmaps, trending recipes)
- ❌ Native mobile app (React Native/MAUI) — deferred post-MVP; MVP ships an installable PWA instead, see [colorlyb-web/docs/mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md)
- ❌ Offline *editing* (offline viewing of cached recipes is in scope via the PWA service worker; offline sync-conflict handling is not)

---

## Architecture Diagrams

Moved to their own files so this overview doesn't grow every time a diagram changes:

- [diagrams/system-context.md](../diagrams/system-context.md) — C4 Level 1
- [diagrams/container-diagram.md](../diagrams/container-diagram.md) — C4 Level 2 (updated: CQRS, Service Bus, Functions, SignalR, Seq)
- [diagrams/component-diagram.md](../diagrams/component-diagram.md) — C4 Level 3, backend (updated: CQRS handlers replace the Service/Repository layering)
- [diagrams/azure-infrastructure.md](../diagrams/azure-infrastructure.md) — deployment topology (updated: Entra External ID, Service Bus, Functions, SignalR)

---

## Data Model

Moved to [docs/database/schema.md](../database/schema.md) (ERD + full DDL). Standalone ERD: [diagrams/entity-relationship.md](../diagrams/entity-relationship.md).

---

## Critical Workflows

Moved to their own files, one per app section, listed in [docs/README.md](../README.md#workflows). The main ones:

- [workflows/recipes.md](../workflows/recipes.md)
- [workflows/camera-color-match.md](../workflows/camera-color-match.md)
- [workflows/recipe-brand-conversion.md](../workflows/recipe-brand-conversion.md)
- [workflows/database-seeding.md](../workflows/database-seeding.md) (updated: batched via Service Bus + Azure Functions)
- [workflows/scan-to-existences.md](../workflows/scan-to-existences.md) (new — barcode / brand-code scanning)

---

## API Contract

Moved to [docs/api/api-contract.md](../api/api-contract.md) (full OpenAPI YAML). Tooling for browsing it: [docs/api/openapi-tooling.md](../api/openapi-tooling.md) (Scalar).

---

## Deployment & Infrastructure

Full resource diagram: [diagrams/azure-infrastructure.md](../diagrams/azure-infrastructure.md). Provisioning approach: [docs/infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md) (Terraform, not ARM/Bicep). CI/CD pipeline: [docs/devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md) (Azure Pipelines, replacing the GitHub Actions example from earlier drafts).

---

## Development Roadmap

### Timeline: 8-10 Weeks

| Phase | Duration | Deliverables |
|-------|----------|---|
| **Phase 0: Local environment and setup (first step)** | Week 1 | Both repos, Aspire AppHost with SQL Server and Flyway in Docker, schema and procedures migrating from empty, API and NextJS skeletons with locale-prefixed routing (`next-intl`) starting locally with no Azure resource |
| **Phase 1: MVP Core** | Weeks 2-4 | Paint database seeding (500 paints, with brand codes and barcodes), search endpoint, color matching algorithm (RGB→LAB→ΔE), basic UI |
| **Phase 2: Recipes** | Weeks 5-6 | Recipe creation/editing (owner-only), CRUD endpoints, Entra External ID auth, favorite paints |
| **Phase 3: Existences & Admin** | Weeks 7-8 | Existences (list, barcode scanner, brand-code OCR, manual entry), Admin paint catalog (incl. brand codes and barcodes) and user management, catalog import progress; recipe brand conversion (incl. the async path) only if time allows — it was already a stretch goal |
| **Phase 4: Polish** | Weeks 9-10 | Performance optimization, error handling, PWA manifest + service worker + Lighthouse audit, security audit, documentation |

> **The first step is the local environment and setup.** It needs no Azure subscription, resource or sign-in, and it is done before any feature, Terraform or pipeline work. Full order and the "done" check: [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md#0-implementation-order-local-environment-first).

### Week 1 Example: Setup Sprint

**Repos (Day 0, before either stack starts):**
- [ ] Create `colorlyb-api` and `colorlyb-web` on GitHub (see [docs/devops/dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo))
- [ ] Clone both as siblings locally (see [docs/devops/ide-setup-macos.md](../devops/ide-setup-macos.md#cloning-two-repos-side-by-side))

**Backend** (`colorlyb-api`):
- [x] Initialize .NET 10 project (`dotnet new web`)
- [ ] Install NuGet packages via Central Package Management (see [docs/devops/dev-environment-standards.md](../devops/dev-environment-standards.md))
- [ ] Setup SQL Server connection + Dapper configuration
- [ ] Create Flyway `database/migrations` + `database/repeatable` folder structure (see [docs/database/migration-strategy.md](../database/migration-strategy.md))
- [ ] .NET Aspire AppHost: SQL Server, Redis, Service Bus emulator, Seq (see [docs/architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md))
- [ ] Setup Serilog → Seq + OpenTelemetry → Azure Monitor pipeline

**Frontend** (`colorlyb-web`):
- [ ] Initialize NextJS 16 (`npx create-next-app`) — see [colorlyb-web/docs/nextjs-framework.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/nextjs-framework.md)
- [ ] Install shadcn/ui (Base UI) + Tailwind CSS v4 + Lucide + Zustand + TanStack Query + Zod/React Hook Form + SignalR client + `next-intl`
- [ ] Create folder structure per [colorlyb-web/docs/folder-structure.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/folder-structure.md): `/app/[locale]/...`, `/components`, `/features`, `/lib`, `/utils`, `/messages`
- [ ] Setup Axios interceptors for Entra External ID auth tokens
- [ ] Environment variables (.env.local)

**DevOps** (after the local environment works; mostly `colorlyb-api`, `azure-pipelines.yml` also in `-web`):
- [ ] Azure Pipelines YAML — both repos (see [docs/devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md))
- [ ] Terraform modules + `dev` environment apply, including `app-configuration` (see [docs/infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md))
- [ ] Azure Key Vault (one per environment: `dev`, `prod`) + Pipelines variable group (see [docs/infrastructure/secrets-management.md](../infrastructure/secrets-management.md))
- [ ] `.editorconfig` + `Directory.Packages.props` + `CLAUDE.md` in `colorlyb-api`; `.editorconfig` + `CLAUDE.md` in `colorlyb-web` (see [docs/devops/dev-environment-standards.md](../devops/dev-environment-standards.md))
- [ ] Seed initial feature flags in Azure App Configuration (see [docs/architecture/feature-flags.md](../architecture/feature-flags.md))

---

## Performance

### Query Optimization

**Color Matching Query** (Most critical):
- Stored procedure pre-converts all 500 paints to LAB on first run
- Query uses indexed access on LabL + LabA + LabB for approximate NN search
- Redis would cache results by RGB input (TTL: 1 hour); not built yet, see [docs/architecture/caching-strategy.md](../architecture/caching-strategy.md)
- Expected query time: **< 200ms**
- Regression protection: Query Store + Azure SQL Insights — see [docs/observability/database-telemetry.md](../observability/database-telemetry.md)

**Search Query:**
- Full-text index on Brand + Name for substring searches
- Expected query time: **< 100ms**

### Caching Strategy

| Data | Cache Layer | TTL | Reason |
|------|---|---|---|
| Explore: brands, a brand's categories, pages of paints (`/explore/brands`, `/explore/brands/{id}`, `/paints`) | The browser and CDN via `ETag` + `Cache-Control` (all three); server memory (`HybridCache`) only for browse pages of `/paints` | 60 seconds in the browser; 5 minutes on the server (cleared at once by a catalog edit through the API) | Everyone sees the same catalog and it changes rarely; the database part is only a few milliseconds, so the server cache is kept small; see [docs/architecture/caching-strategy.md](../architecture/caching-strategy.md) |
| Color match results | Redis | 1 hour | User might repeat same color (not built yet) |
| Recipe details | Browser (React Query) | 5 minutes | User viewing their own recipes |
| User session | Browser (JWT) | 7 days | Minimize auth calls |

### Resiliency

Retries, circuit breaking, and timeouts on outbound calls (third-party APIs, SQL transient errors) via Polly — see [docs/architecture/resiliency.md](../architecture/resiliency.md).

### End-to-end tracing

A single color-match request traces across Next.js → API → handler → Dapper/SQL → Redis as one connected OpenTelemetry trace, visible locally in the Aspire dashboard and in production in Azure Monitor — see [docs/observability/telemetry-strategy.md](../observability/telemetry-strategy.md).

---

## Testing Strategy

Moved to [docs/testing/testing-strategy.md](../testing/testing-strategy.md) — now covers xUnit (unit + integration, real Testcontainers SQL Server), Vitest/RTL (frontend components), and **Playwright** (E2E, including the camera color-match flow with a synthetic video track).

---

## Security Checklist

- [ ] HTTPS only (TLS 1.3)
- [ ] 15-minute access tokens (Microsoft Entra External ID) and a 7-day session limit in the web app
- [ ] CORS configuration (only trusted origins)
- [ ] SQL injection prevention (Dapper parameterized queries)
- [ ] Rate limiting — tiered by endpoint cost/risk (100/min default, down to 5/min for avatar upload and 1 per 5 min for the search reindex tool, up to 300/min for Admin routes), not one flat number — see [docs/architecture/rate-limiting-and-cors.md](../architecture/rate-limiting-and-cors.md)
- [ ] Input validation (brand names, paint names sanitized) via FluentValidation validators that each endpoint runs before its handler
- [ ] File upload validation (profile photos): size/type/dimension limits enforced server-side by content sniffing, not client-supplied metadata — see [docs/architecture/user-avatar-storage.md](../architecture/user-avatar-storage.md#validation-limits--chosen-deliberately-not-defaults)
- [ ] Paint-identification photos (Existences "Read code"): authenticated, rate-limited, size-checked, never stored — see [docs/architecture/existences.md](../architecture/existences.md#cost-limits-and-security)
- [ ] Recipe access is owner-only, enforced inside the stored procedures (someone else's recipe id returns 404) — see [docs/database/schema.md](../database/schema.md#recipe-visibility-owner-only)
- [ ] Dependency scanning (GitHub Dependabot — settled now that GitHub is the confirmed git platform, enabled per-repo on both `colorlyb-api` and `colorlyb-web`)
- [ ] Secrets management (Azure Key Vault, referenced from Azure Pipelines variable groups and Terraform — see [docs/infrastructure/secrets-management.md](../infrastructure/secrets-management.md) for runtime consumption and local dev)
- [ ] GDPR compliance (user data deletion endpoint)
- [ ] Content Security Policy (CSP) headers

---

## Known Limitations & Future Work

### MVP Limitations
1. **No offline editing** → offline *viewing* of cached recipes ships via the PWA service worker ([colorlyb-web/docs/mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md)); full offline editing with sync-conflict resolution is future work
2. **Paint database is static** → Add admin panel to manually add new paints (Phase 2), fed through the batched import workflow ([workflows/database-seeding.md](../workflows/database-seeding.md))
3. **No machine learning** → Future: train a model on user paint swatches to improve matching
4. **No ARCore/ARKit** → Separate app (app #3: LoS validator)
5. **No dilution scanner** → Separate app (app #4)

### Post-MVP Features
- [ ] Native mobile app (React Native), if PWA gaps (push notifications, iOS Safari limitations) actually block users — see the revisit trigger in [colorlyb-web/docs/mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md)
- [ ] Quantities in Existences ("I have 3 Leadbelchers") — MVP Existences records owned / not owned only
- [ ] Shopping list generator ("Buy these paints for this recipe") — now easy to build on Existences: a recipe's ingredients minus the paints you own
- [ ] Warhammer 40K faction integration (suggest recipes per army)
- [ ] Video tutorial integration (YouTube embed best practices)
- [ ] Export recipes to PDF
- [ ] API for third-party integrations
- [ ] Paint collections ("Necron Army", "Base Colors") — grouping favorite paints; was listed under the old "Favorites & Collections" feature but never designed

---

## References

- **Color Science:** [CIE 1976 L*a*b* Standard](https://en.wikipedia.org/wiki/CIELAB_color_space)
- **ΔE Calculation:** [Delta E 76, 94, 2000 Comparison](https://www.colorwiki.com/wiki/Delta_E:_The_L*a*b*_Color_Difference)
- **Canvas API:** [MDN CanvasRenderingContext2D.getImageData()](https://developer.mozilla.org/en-US/docs/Web/API/CanvasRenderingContext2D/getImageData) — see [colorlyb-web/docs/camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/camera-color-extraction.md) for why this replaced OpenCV.js
- **.NET 10:** [Microsoft Docs](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10)
- **NextJS 16:** [Next.js Documentation](https://nextjs.org/docs)
- **Dapper:** [Dapper GitHub](https://github.com/DapperLib/Dapper)
- **Flyway:** [Flyway Documentation](https://documentation.red-gate.com/flyway)
- **.NET Aspire:** [Microsoft Docs](https://learn.microsoft.com/en-us/dotnet/aspire/)
- **Scalar:** [Scalar Documentation](https://guides.scalar.com/scalar/scalar-api-references/net-integration)

---

## Contact & Support

**Project Lead:** Eduardo
**GitHub Repos:** Two, not one — see [docs/devops/dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo)
  - Backend + DB + infra: `colorlyb-api` (`https://github.com/your-org/colorlyb-api` — placeholder org, update once the repo exists)
  - Frontend: `colorlyb-web` (`https://github.com/your-org/colorlyb-web`)
**Issues:** GitHub Issues, filed against whichever repo the work belongs to
**Discussions:** GitHub Discussions (org-level, not per-repo, so a cross-cutting question isn't stuck picking one repo)

---

**Last Updated:** 2026-08-01
**Status:** MVP Planning Phase — technology decisions finalized for all pending items, see [pendings.md](pendings.md)
