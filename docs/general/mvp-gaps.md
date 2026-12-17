# MVP Gap Analysis: Open Architecture Decisions

An audit, now fully resolved. Everything below was confirmed **absent or incomplete** across the doc tree when this file was first written; each row now links to where it was decided. Unlike [pendings.md](pendings.md), which tracks resolutions to questions the original MVP doc already raised, this tracked gaps *found by auditing the doc set itself*. Same lifecycle as `pendings.md` items, just compressed into one pass instead of many: found → decided → documented → linked here.

Severity was about **risk if skipped for MVP launch**, not overall importance — a High item was something that produces wrong data, a security hole, or breaks the app's flagship feature; a Low item was real but deferrable without breaking anything. Kept for context on why each was worth resolving now rather than later.

## Backend

| Gap | Severity | Resolution | Doc |
|---|---|---|---|
| **Dapper transaction handling for multi-statement operations** | High | `CreateRecipe` + its ingredients insert inside one T-SQL transaction, inside `sp_CreatePaintRecipe`, via a table-valued parameter — not a C#-side `IDbTransaction`. General pattern for any future multi-table write. | [database/schema.md](../database/schema.md#multi-statement-consistency-transactional-stored-procedures), handler updated in [architecture/backend-architecture.md](../architecture/backend-architecture.md) |
| **Soft-delete query filtering convention** | High | `vw_ActivePaints`/`vw_ActiveUsers` views bake in `WHERE IsDeleted = 0` once; every read stored procedure selects from the view, never the base table. | [database/schema.md](../database/schema.md#soft-delete-filtering-query-the-views-not-the-tables) |
| **Least-privilege SQL login for the app** | High | App Service system-assigned Managed Identity, mapped to a contained DB user in a custom `db_executor` role — `EXECUTE`-only, no table grants. Passwordless connection string. | [infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md#least-privilege-database-access-managed-identity-not-the-aad-admin) |
| **Database backup / disaster recovery** | High | Explicit PITR retention (35 days prod / 7 days dev) + geo-redundant backup storage for prod, via Terraform. Quarterly restore drill noted as an ops practice, not automatable. | [infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md#backup--disaster-recovery) |
| **GDPR data deletion** | High | Real erasure path distinct from Admin suspend: anonymizes `Email`/`Username` in place and removes the user's own recipes and favorite paints in the same transaction, plus a Microsoft Graph call to delete the Entra identity. Self-service `DELETE /api/users/me`. | [auth/authentication-strategy.md](../auth/authentication-strategy.md#gdpr-erasure-anonymize-dont-just-suspend), [api/api-contract.md](../api/api-contract.md) |
| **Redis caching implementation** | Medium | `IDistributedCache` + `Microsoft.Extensions.Caching.StackExchangeRedis`. Cache-key convention (`{domain}:{operation}:{params}`), TTL-only invalidation (no active invalidation — accepted staleness tradeoff, explained). | [architecture/caching-strategy.md](../architecture/caching-strategy.md) |
| **Rate limiting policy detail** | Medium | `Microsoft.AspNetCore.RateLimiting`, sliding window, partitioned by user ID (authenticated) or IP (anonymous), stricter limit on `MatchColor`. | [architecture/rate-limiting-and-cors.md](../architecture/rate-limiting-and-cors.md) |
| **CORS policy detail** | Medium | Explicit origin allowlist (`www.<domain>`, `dev.<domain>`, localhost; no preview wildcard) — no `AllowAnyOrigin()`. | [architecture/rate-limiting-and-cors.md](../architecture/rate-limiting-and-cors.md) |
| **API versioning strategy** | Medium | Implemented, not just decided: `Asp.Versioning.Http`, URL-segment (`/api/v1/...`), wired into the self-registering `IEndpoint` group so no slice hardcodes a version. Additive-only within `v1`; a breaking change gets `/api/v2/...` alongside the untouched original. | [api/api-contract.md](../api/api-contract.md#versioning), [architecture/backend-architecture.md](../architecture/backend-architecture.md#api-versioning-url-segment-via-aspversioninghttp) |
| **DI lifetime conventions** | Low | Stated explicitly: `IDbConnection` Scoped, Wolverine handlers static (no lifetime; services arrive as method parameters), `IDistributedCache` Singleton. | [architecture/backend-architecture.md](../architecture/backend-architecture.md#dependency-injection-lifetimes) |
| **Logging PII policy** | Low | Handler logging records the message *type name* only, never the object — explicit rule against `{@Request}`-style destructuring or message-body logging for anything touching `Email`/`Username`. | [architecture/backend-architecture.md](../architecture/backend-architecture.md#pipeline-wolverine-middleware-policies-and-tracing-the-one-cross-cutting-layer) |

## Frontend

| Gap | Severity | Resolution | Doc |
|---|---|---|---|
| **OpenCV.js implementation detail** | High | Replaced OpenCV.js entirely — a plain Canvas `getImageData()` + mode-bucketed pixel sampling over a fixed ROI, no external library. Azure AI Vision was evaluated and ruled out: its Color feature snaps to ~12 named colors, incompatible with the ΔE < 5 accuracy requirement. Full trade-off table included. | [frontend/camera-color-extraction.md](../frontend/camera-color-extraction.md) |
| **Frontend error handling / display strategy** | High | PrimeReact's own `Toast` (via a shared ref) wired to a global TanStack Query `MutationCache.onError`, plus Next.js `error.tsx` route-segment boundaries for render-time errors. | [frontend/error-handling-strategy.md](../frontend/error-handling-strategy.md) |
| **SEO / metadata strategy** | Medium | Per-page `generateMetadata` + Open Graph tags, a static OG image for MVP (dynamic per-recipe deferred, reasoning included), `app/sitemap.ts` + `app/robots.ts`. | [frontend/seo-metadata-strategy.md](../frontend/seo-metadata-strategy.md) |
| **API contract drift detection (cross-repo)** | Medium | A CI step in the web pipeline diffs a freshly-generated `openapi-typescript` output against the checked-in `lib/api-types.ts`, piggybacking on the existing cross-repo E2E trigger. | [api/openapi-tooling.md](../api/openapi-tooling.md#api-contract-drift-detection-cross-repo), [devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md) |
| **Loading states / skeleton UI pattern** | Low | `loading.tsx` per route segment + PrimeReact `Skeleton`, TanStack Query `isPending` for client-side query loading. | [frontend/folder-structure.md](../frontend/folder-structure.md#loading-states) |
| **Frontend env var / config management** | Low | One documented variable (`NEXT_PUBLIC_API_URL`) + `.env.example` convention; per-environment values are baked in at build time by the web pipeline (`NEXT_PUBLIC_*`) and set as App Service app settings (server-only values). | [frontend/folder-structure.md](../frontend/folder-structure.md#environment-variables) |

## Cross-cutting

| Gap | Severity | Resolution | Doc |
|---|---|---|---|
| **Content Security Policy (CSP) headers** | Low | `next.config.ts` `headers()`, explicit `connect-src` allowlist (api URL + SignalR), no third-party service. | [frontend/nextjs-framework.md](../frontend/nextjs-framework.md#content-security-policy) |

## What's explicitly *not* a gap

Worth stating so this list doesn't grow to include things that were deliberately scoped out already: read replicas/DB scaling, live collaborative recipe editing and RTL language support are previously and explicitly deferred post-MVP decisions (see [realtime-signalr.md](../frontend/realtime-signalr.md) and [localization-strategy.md](../frontend/i18n/localization-strategy.md)), and every community feature (comments, moderation, public recipes, notifications) was removed from the product entirely (see [pendings.md](pendings.md) #49) — not oversights, and not repeated here.
