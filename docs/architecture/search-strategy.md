# Search: Meilisearch (Paints)

Typo-tolerant text search for the paint lists, built on [Meilisearch](https://github.com/meilisearch/meilisearch-dotnet) (official .NET SDK). It sits behind the `q` filter of Explore (`GET /api/v1/paints`), Favorites and Existences. SQL Server stays the source of truth and keeps doing every other filter, the sorting and the paging.

> **Current implementation:** built and run locally by the AppHost, tested against a real Meilisearch container. Not built: the Azure hosting ([Infrastructure](#infrastructure-self-hosted-container-no-managed-azure-offering)). If Meilisearch is off, down or has no hit, the lists use the SQL `LIKE` they had before, so nothing depends on it.

## What "semantic search" means here

Meilisearch has two modes. This app uses the first.

| Mode | What it does | Cost | Fits this app? |
|---|---|---|---|
| **Classic search** (typo-tolerant, ranked full text) ✅ | Prefix matching, typo tolerance ("leed belcher" finds "Leadbelcher"), ranking rules. No model involved | Free, self-hosted, a few milliseconds at this catalog size | **Chosen.** Paint names and brands are short product names, which is what this is built for |
| **Hybrid / vector search** (embeddings) | Matches meaning: "dark red armor" could find "Mephiston Red" | Needs an embedder (an embeddings API or a hosted model): a cost per query plus latency | Not needed. Nobody has asked for natural-language color questions, and the camera match already answers "what is this color" with RGB and ΔE |

Revisit hybrid search only if real usage shows people typing descriptions instead of names.

## How a search runs

```mermaid
sequenceDiagram
    participant App as Web app
    participant API as .NET API
    participant MS as Meilisearch
    participant DB as SQL Server

    App->>API: GET /api/v1/paints?q=leadbelchr&brand=citadel
    API->>MS: search "leadbelchr" (brand, category)
    MS-->>API: paint ids, best match first
    API->>DB: sp_ListPaints with those ids (@UseMatches = 1)
    Note over DB: every other filter, the sort, the paging,<br/>the total and the user's own marks
    DB-->>API: one page and the total
    API-->>App: 200
```

Meilisearch answers one question, *which paints match these words*, and returns only ids. SQL Server joins them to the paints and applies everything else, so Explore, Favorites and Existences keep every filter, sort and per-user flag they have, and a search result can never show a removed paint or someone else's list.

- **Order.** With the default sort the best match comes first. Any other sort (`name`, `code`, `color`) is applied to the matches as usual.
- **How many.** One search returns at most 5,000 ids, more than the whole catalog is expected to be. The brand and category filters are also given to the engine, so a broad word cannot crowd out the paints they keep.
- **Cache.** A page with `q` is never cached ([caching-strategy.md](caching-strategy.md)), so a search never shows stale results.

### What matches

| Typed | Finds |
|---|---|
| `Leadbelchr`, `mephistn red` | The paint, despite the typo (one typo from 3 letters, two from 7) |
| `gld`, `skn tone` | `Gold`, `Skin Tone`: a short word may miss a letter, which people do when typing fast. The best match comes first, and a short word can also pull in a few near words (`gld` also finds `Gloomy Grey`) after it |
| `blanko muerto` | The Spanish name (`NameEs`) |
| `vallejo white` | Words may come from the name and the brand: every word has to match |
| `70.951`, `70951`, `70 951`, `70.9` | The paint with that code. Codes tolerate **no** typos: `70.952` is a different paint, not a typo of `70.951`, and finds nothing |
| `73.510` | A paint by the code printed on one of its bottles ([paint packages](../database/schema.md#paint-packages-one-paint-several-bottles)) |

Names rank above the Spanish name, then codes, then the brand and category. Words must be the start of a word in the name: Meilisearch has no "middle of a word" search, so `belcher` does not find `Leadbelcher`.

### When SQL does the search instead

The plain `LIKE '%q%'` over the name and the code (see [schema.md](../database/schema.md#explore-one-filter-function-three-lists)) runs, unchanged, when:

1. **No engine is configured** (`Meilisearch:Url` empty). Every test that is not about search runs this way.
2. **The engine is down or too slow** (more than 3 seconds, or an error). The failure is logged and searches go straight to SQL for 30 seconds before trying the engine again, so a dead engine does not add a wait to every request.
3. **The engine finds nothing.** This is what makes `belcher` find `Leadbelcher`, and it also covers a new or emptied index: until it is filled, every search finds nothing and SQL answers.

So the engine can only add results (typos, ranking); it cannot take away a result SQL could find, except that when it does find something, words inside a name that are not the start of a word are not looked for.

## The index is derived, never authoritative

Every write goes to SQL Server first. Then the same request tells the index to follow:

| Where | When |
|---|---|
| `POST /paints`, `PUT /paints/{id}` | After the stored procedure succeeds |
| Catalog import (`Colorly.Core/CatalogImporter.cs`, run by the Functions host) | Once per batch, for the paints the batch saved |
| `POST /admin/search/reindex` | Rebuilds everything |
| API start-up | Creates the index and, if it holds nothing, fills it |

`SyncAsync(paintIds)` does not trust the caller to say what changed. It reads those paints from SQL Server (`sp_ListPaintSearchDocuments`, which returns only active paints of active brands), adds or updates the ones it gets back, and deletes the ones it does not. A paint that was discontinued stays; a paint or brand that was removed disappears from search with no extra code.

- **A failed sync never fails the request.** The paint is already saved; the failure is logged ("search will miss them until a reindex") and the next reindex heals it.
- **It waits for the engine.** Meilisearch applies writes as background tasks; the sync waits for its task, so a paint an Admin saves is searchable by the time the response arrives (a few tens of milliseconds, Admin-only and rare).
- **A reindex** empties the index and re-adds every paint in batches of 1,000. For a moment searches find nothing and SQL answers. The route is Admin-only and limited to one call per 5 minutes ([rate-limiting-and-cors.md](rate-limiting-and-cors.md)). It answers `503` when search is not configured or cannot be reached.
- **Start-up** retries for up to five minutes, because the engine may start after the API. Settings are re-applied on each start, so a change to them ships with the code.

## What is indexed

One document per paint: `id`, `brandId`, `brand`, `name`, `nameEs`, `brandCode`, `codeNormalized` (the code without dots, dashes and spaces), `packageCodes` (as printed and without separators) and `category`. Colors, finish, barcodes and the user's marks stay in SQL Server and are never searched.

Settings (`MeilisearchPaintSearch.Settings()`): searchable attributes in the order above; `brandId`, `brand`, `category` filterable; only `id` returned; typo tolerance from 3 letters (one) and 7 letters (two), switched off on the three code attributes; at most 5,000 hits. Each search uses the *all words must match* strategy, so extra words narrow a search instead of widening it.

## Configuration

| Setting | Meaning |
|---|---|
| `Meilisearch:Url` | The engine. Empty turns search off |
| `Meilisearch:MasterKey` | A secret: User Secrets locally, Key Vault when deployed. Never in a committed file |
| `Meilisearch:Index` | Index name, default `paints` |
| `Meilisearch:Timeout`, `Meilisearch:RetryAfter` | 3 seconds per call; 30 seconds of going straight to SQL after a failure |
| `Meilisearch:BootstrapOnStart` | Default `true`; tests turn it off |

The AppHost runs the container, generates the master key once and keeps it in the AppHost's user secrets (nothing is committed), and passes both settings to the API and the Functions host. See [dotnet-aspire.md](dotnet-aspire.md).

`/health/ready` lists a `search` check. It reports **Degraded**, never Unhealthy, when the engine is down: the API still works, so it must not be taken out of rotation.

## Where the code is

| Part | File |
|---|---|
| Interface, no-op stand-in, document, options | `Colorly.Core/Search/` |
| Meilisearch implementation (search, sync, reindex, settings) | `Colorly.Core/Search/MeilisearchPaintSearch.cs` |
| Turning `q` into ids for a query (`ApplyTextSearchAsync`) | `Colorly.Api/Features/Paints/PaintFilter.cs` |
| Reindex route | `Colorly.Api/Features/Admin/ReindexSearch.cs` |
| Start-up and health check | `Colorly.Api/Common/Search/PaintSearchBootstrap.cs` |
| SQL: match table type, document procedure, `@UseMatches` on the three list procedures | `V11__paint_search_matches.sql`, `R__sp_ListPaintSearchDocuments.sql`, `R__sp_ListPaints.sql`, `R__sp_ListFavoritePaints.sql`, `R__sp_ListInventory.sql` |
| Tests (real Meilisearch container) | `tests/Colorly.Api.IntegrationTests/Api/PaintSearchTests.cs`, `MeilisearchFixture.cs` |

The package is `Meilisearch` (the official SDK), pinned in `Directory.Packages.props`.

## Infrastructure: self-hosted container, no managed Azure offering

**Not built.** Azure has no first-party Meilisearch service, so a deployed environment runs it as a container, sized to avoid cost, as everything else in this project is. **One instance with one index** (`paints`); a catalog of a few thousand paints fits the smallest Container Apps size.

| Option | Cost | Ops burden | Verdict |
|---|---|---|---|
| **Azure Container Apps, single instance, 0.25 vCPU / 0.5 Gi, Azure Files volume** ✅ | A few dollars a month; no scale to zero, so the index stays warm | Low: one container | Matches the catalog's size |
| Azure Kubernetes Service | Higher: control plane plus nodes | High | Out of proportion for one small container |
| Meilisearch Cloud (the vendor's service) | Predictable, billed in USD outside Azure | None | A real option if self-hosting becomes a burden |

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
        secret_name = "meili-master-key"   # from Key Vault, see secrets-management.md
      }
      volume_mounts {
        name = "meili-data"
        path = "/meili_data"               # the index files; must survive restarts
      }
    }
    volume {
      name         = "meili-data"
      storage_type = "AzureFile"
      storage_name = azurerm_container_app_environment_storage.meili.name
    }
  }

  ingress {
    external_enabled = false   # the API is the only caller, never the browser
    target_port      = 7700
  }
}
```

- **No public endpoint.** Only the API and the Functions host call Meilisearch, so there is no CORS story and no separate auth layer beyond its master key.
- **A volume keeps the index across restarts.** Without one, a restart means an empty index: searches use SQL until the API's start-up (or an Admin) refills it. Survivable, but avoidable, and the volume costs little at this size.
- **The master key comes from Key Vault**, like every other secret ([secrets-management.md](../infrastructure/secrets-management.md)), never a plain variable in a `.tfvars` file.
- **Image version.** The AppHost, the tests and this module use the same `getmeili/meilisearch:v1.11`. Move them together, and re-run the search tests when you do.
