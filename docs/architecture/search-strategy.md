# Search: Meilisearch (Paints)

Replaces the SQL `FULLTEXT INDEX` on `Paints(BrandId, Name)` (see [schema.md](../database/schema.md)) as the engine behind `GET /api/paints`, per the explicit ask to use [Meilisearch](https://github.com/meilisearch/meilisearch-dotnet) (official .NET SDK) for paint search. A second index for community recipe search existed in an earlier version of this doc; it was removed with the community features (pendings #49), since recipes are now private and a user's own list is a plain SQL query.

## What "semantic search" means here — set expectations before choosing anything

Meilisearch ships two genuinely different search modes, and they have very different cost/complexity profiles. Worth being explicit about which one this doc chooses, since "semantic search" is often assumed to mean the second:

| Mode | What it does | Cost/complexity | Fits this app? |
|---|---|---|---|
| **Classic search** (typo-tolerant, ranked full-text) ✅ | Prefix matching, typo tolerance ("leed belcher" → "Leadbelcher"), configurable ranking rules, filtering/faceting — no ML model involved | Free, self-hosted, sub-10ms on a catalog this size | **Chosen** — paint names/brands are short, structured strings (a product-name lookup, not a natural-language question), which is exactly what typo-tolerant keyword search is built for |
| **Hybrid/vector search** (Meilisearch's AI-powered search, embeddings-based) | Understands meaning/intent — "dark red armor color" could match "Mephiston Red" without sharing a word | Requires configuring an embedder (OpenAI's embedding API, or a self-hosted model) — real per-query cost and added latency, on top of Meilisearch itself | Not needed for MVP — nobody has described the search box as needing to answer natural-language color questions; camera color-match already covers "what's this color" via RGB/ΔE, not text |

**Decision: classic typo-tolerant search for MVP, not vector/hybrid search.** If real usage shows people typing descriptive queries ("warm skin tone" style) rather than names, that's the trigger to revisit hybrid search and budget for an embedder — not something to build speculatively now.

## Why Meilisearch over the existing SQL `FULLTEXT INDEX`

| | SQL `FULLTEXT INDEX` (current) | Meilisearch |
|---|---|---|
| Typo tolerance | None — "Leadbelchr" returns nothing | Built-in, no configuration needed |
| Relevance ranking | Basic (`CONTAINSTABLE` rank score) | Configurable ranking rules (typo → proximity → attribute → exactness), tuned for exactly this use case out of the box |
| Latency at this catalog size (~500-2,000 paints) | Fine | Also fine — the win here is quality of results, not raw speed |
| Ops burden | None — already inside SQL Server | One more thing to run (self-hosted container — no managed Azure offering, see "Infrastructure" below) |

The catalog is small enough that raw performance was never the problem with `FULLTEXT INDEX` — result quality (a user fat-fingering a brand/paint name gets zero results today) is, and that's precisely what Meilisearch's classic mode fixes without reaching for anything heavier.

## SQL Server stays the system of record — Meilisearch is a derived index, never authoritative

This is the property that makes adding a second data store safe rather than a source of drift: every write still goes to SQL Server first (`CreatePaint`/`UpdatePaint`/paint soft-delete — all Admin-only, all already going through `sp_CreatePaint`-style stored procedures per [backend-architecture.md](backend-architecture.md)), and the same handler pushes the equivalent change to Meilisearch's index as a second step. If the index ever drifts from the database (a failed sync call, a manual DB edit), the fix is always "rebuild the index from `vw_ActivePaints`," never "trust the index and reconcile the database" — Meilisearch never becomes a thing that needs its own backup/DR story.

```csharp
// Features/Paints/CreatePaint.cs — Handler excerpt
public static class CreatePaintHandler
{
    public static async Task<Result<int>> Handle(CreatePaintCommand command, IDbConnection db, IMeilisearchClient search, CancellationToken ct)
    {
        var paintId = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "sp_CreatePaint", /* ... */, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        // Synchronous, not queued — a single HTTP call to a local/VNet-adjacent Meilisearch
        // instance is fast (~10-20ms) and this is an Admin-only, low-frequency action (adding
        // one paint), not a hot path — see messaging.md's "what NOT to move to a queue."
        var index = search.Index("paints");
        await index.AddDocumentsAsync(new[] { PaintDocument.FromCommand(paintId, command) }, cancellationToken: ct);

        return Result<int>.Success(paintId);
    }
}
```

Soft-deleting a paint (`Paints.IsDeleted = 1`) removes the corresponding document from the index the same way (`index.DeleteOneDocumentAsync(paintId)`), so a soft-deleted paint stops showing up in search results immediately, consistent with `vw_ActivePaints` already excluding it from every other read path.

**Bulk catalog seed** (the batched Service Bus import in [database-seeding.md](../workflows/database-seeding.md)) pushes a batch to Meilisearch (`AddDocumentsAsync`, which accepts an array) alongside each SQL batch insert, same transaction boundary as far as "both happen or the batch is retried" — Meilisearch's own batching is what makes indexing 500+ documents in a handful of calls cheap rather than one HTTP round-trip per paint.

**Recovery**: `POST /api/admin/search/reindex` (Admin-only, new endpoint) does a full rebuild — reads every row from `vw_ActivePaints`, clears the index, re-adds everything. Cheap safety net for the rare "index and DB disagree" case; not a scheduled job for MVP, just a button an Admin can press.

## `SearchPaints.cs` after this change

```csharp
// Features/Paints/SearchPaints.cs

public record SearchPaintsQuery(string? Q, string? Brand, string? Category, int Skip = 0, int Take = 20) : IQuery;

public static class SearchPaintsHandler
{
    public static async Task<Result<PaginatedPaintsDto>> Handle(SearchPaintsQuery query, IMeilisearchClient search, CancellationToken ct)
    {
        var index = search.Index("paints");
        var results = await index.SearchAsync<PaintDocument>(query.Q ?? "", new SearchQuery
        {
            // brand and category are both filterable attributes of the index; each given one narrows the result
            Filter = BuildFilter(query.Brand, query.Category),
            Offset = query.Skip,
            Limit = query.Take,
        }, cancellationToken: ct);

        // Meilisearch's own offset/limit does the paging — see "Pagination" in database/schema.md
        return Result<PaginatedPaintsDto>.Success(new PaginatedPaintsDto(results.Hits.Select(h => h.ToDto()).ToList(), results.EstimatedTotalHits));
    }
}
```

No `IDbConnection` in this handler at all — paint search reads exclusively from Meilisearch now; `SearchPaints` is the one slice in `Features/Paints/` that doesn't touch SQL Server directly, which is a deliberate, visible signal (in the handler's own constructor) of what changed. `MatchColor.cs` (camera color-match, RGB→ΔE) is untouched — that's a numeric nearest-neighbor query against `LabL`/`LabA`/`LabB`, not a text search, and stays exactly as specified in [backend-architecture.md](backend-architecture.md).

**API contract is unchanged** — `GET /api/paints` keeps the same `q`/`brand`/`category`/`skip`/`take` parameters, returning `PaginatedPaintsResponse` (see [api-contract.md](../api/api-contract.md)). This is purely an implementation swap behind an existing endpoint, consistent with the "additive only" API versioning policy — nothing for the frontend to change.

> **Current implementation:** Meilisearch is not built. `GET /api/v1/paints` filters in SQL Server: `q` is a case-ignoring `LIKE` over the paint name and brand code (a code matches however it is typed: `70.951`, `70951`, `70 951`), next to the brand, category, finish, color-family and discontinued filters, all through `dbo.fn_FilteredPaints`. There is no typo tolerance. Pages are cached on the server ([caching-strategy.md](caching-strategy.md)). Move to Meilisearch if painters ask for typo tolerance or the catalog outgrows `LIKE`.

## Interaction with the existing Redis cache

[caching-strategy.md](caching-strategy.md) previously cached `paints:search:*` results in Redis for 24 hours, specifically to avoid repeated `FULLTEXT INDEX` scans. Meilisearch's own index is already sub-10ms for a catalog this size — caching in front of it adds staleness risk (a 24-hour-stale search result on top of an index that updates in near-real-time) without a meaningful latency win. **Drop the Redis cache for paint search specifically**; keep it for color-match results (`paints:match:*`), which is a genuinely different cost profile (a ΔE computation against 500+ rows, not an already-fast index lookup) — see the updated [caching-strategy.md](caching-strategy.md).

## Infrastructure: self-hosted container, no managed Azure Meilisearch offering

Azure has no first-party Meilisearch service, so this runs as a container — sized and hosted specifically to avoid the cost this project has been careful about everywhere else (Basic/free SKUs in dev, right-sized in prod). **One Meilisearch instance with one index** (`paints`); a ~500-2,000-paint catalog is well within the smallest Container Apps SKU below:

| Option | Cost | Ops burden | Verdict |
|---|---|---|---|
| **Azure Container Apps, single instance, 0.25 vCPU / 0.5Gi, Azure Files-backed volume** ✅ | Smallest Container Apps SKU — a few dollars/month at this scale, scale-to-zero not used since the index needs to stay warm | Low — no cluster to manage, just one container | Matches the catalog's actual size (hundreds to a couple thousand paints); Meilisearch's own resource footprint is small at this document count |
| Azure Kubernetes Service | Higher (cluster control-plane + node cost even at minimum size) | High | Wildly disproportionate for one small, stateful container — the project has no other AKS workload to justify the cluster overhead |
| Meilisearch Cloud (the vendor's own managed offering) | Predictable but an added per-month cost, in USD, outside Azure billing | None | A real option if avoiding self-hosting entirely is worth the cost — revisit if the self-hosted container becomes an actual ops burden; not chosen for MVP purely to stay inside the existing Azure billing/ops footprint everything else in this project uses |

```hcl
# infra/terraform/modules/search/main.tf
resource "azurerm_container_app_environment" "search" {
  name                       = "colorly-search-env-${var.environment}"
  resource_group_name        = var.resource_group_name
  location                   = var.location
  log_analytics_workspace_id = var.log_analytics_workspace_id
}

resource "azurerm_container_app" "meilisearch" {
  name                         = "colorly-meilisearch-${var.environment}"
  container_app_environment_id = azurerm_container_app_environment.search.id
  resource_group_name          = var.resource_group_name
  revision_mode                 = "Single"

  template {
    container {
      name   = "meilisearch"
      image  = "getmeili/meilisearch:v1.11"
      cpu    = 0.25
      memory = "0.5Gi"
      env {
        name        = "MEILI_MASTER_KEY"
        secret_name = "meili-master-key"   # sourced from Key Vault — see secrets-management.md
      }
      volume_mounts {
        name = "meili-data"
        path = "/meili_data"               # LMDB index data — must persist across restarts
      }
    }
    volume {
      name         = "meili-data"
      storage_type = "AzureFile"
      storage_name = azurerm_container_app_environment_storage.meili.name
    }
  }

  ingress {
    external_enabled = false   # VNet-internal only — the API is the only caller, never the browser
    target_port      = 7700
  }
}
```

- **`ingress.external_enabled = false`**: Meilisearch is called by the API server only (server-to-server), never directly from the browser — no public endpoint, no CORS story, no separate auth layer to build on top of Meilisearch's own master-key auth.
- **Persistent volume is required, not optional**: Meilisearch stores its index as LMDB files on disk; without a mounted volume, a container restart (redeploy, a Container Apps platform event) means a full reindex from `vw_ActivePaints` is needed — survivable (that's what the recovery endpoint above is for) but avoidable, and the volume costs very little at this data size.
- **Master key in Key Vault**, referenced the same way every other secret in this project is — see [secrets-management.md](../infrastructure/secrets-management.md) — never a plaintext env var in a `.tfvars` file.

## Local development

Meilisearch joins the Aspire AppHost as one more container resource, alongside SQL/Redis/Service Bus/Seq — see the updated [dotnet-aspire.md](dotnet-aspire.md).

## Package

`Meilisearch` — the official .NET SDK ([meilisearch-dotnet](https://github.com/meilisearch/meilisearch-dotnet), per [Meilisearch's SDK docs](https://www.meilisearch.com/docs/resources/help/sdks)) — added to `Directory.Packages.props` per the Central Package Management convention in [dev-environment-standards.md](../devops/dev-environment-standards.md).
