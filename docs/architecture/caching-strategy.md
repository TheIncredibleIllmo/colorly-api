# Caching

How the backend keeps the catalog fast: what is cached, where, for how long, what clears it, and, as important, what is deliberately **not** cached and why.

> **Current implementation:** built in `Colorly.Api/Common/Caching/`. Two layers: HTTP caching (`ETag`, `Cache-Control`) on the three catalog reads, and a small server cache (`HybridCache`, in memory per API instance) for **browse pages of `GET /paints`** only. Redis as a shared second level is **not** wired (see "Later: Redis"). Color-match results are not cached.

## The rule used to decide

A cache is added only where all three hold: the data is **the same for everyone**, it **rarely changes**, and the uncached read is **measurably slow** (measured warm, not on the first call). Anything that fails one stays uncached. The measurements, in a SQL Server container on a laptop, warm, per call:

| Read | At 3,000 paints (a generous catalog) | At 30,000 | Verdict |
|---|---|---|---|
| `GET /explore/brands` (`sp_ListExploreBrands`) | 2 ms | 9 ms | Not worth a server cache |
| `GET /explore/brands/{id}` (`sp_ListExploreCategories`) | 2 ms | 10 ms | Not worth a server cache |
| `GET /paints`, a filtered browse page | 3 to 10 ms | 9 to 54 ms | Cached (browse pages only) |
| `GET /paints`, the unfiltered first page | 18 ms | 117 ms | Cached |
| `GET /paints?q=…`, free text | 10 ms | 80 ms | Not cached: a key per search term |
| Existences and Favorites lists | 5 to 10 ms | not measured | Not cached: per user, changes with every heart |

An earlier version of this feature cached all three reads and counted the first request through the API (which includes plan compilation and JIT, 44 to 126 ms) as the uncached cost. Measured warm, two of the three reads cost about 2 ms, so those caches were removed. Separately, the paint-list procedure had `OPTION (RECOMPILE)`, which cost about 10 ms per call; see [schema.md](../database/schema.md#explore-one-filter-function-three-lists).

## 1. HTTP caching: the layer that matters most

The three catalog reads (`/explore/brands`, `/explore/brands/{id}`, `/paints`) are sent as JSON with:

- `ETag` (weak, a hash of the body). A client that sends `If-None-Match` with it gets `304 Not Modified` and no body while nothing changed. The server still runs the handler to compute the tag, so a 304 saves bandwidth and client work, not the database read.
- `Cache-Control: public, max-age=60, stale-while-revalidate=300` for anonymous callers: browsers and a CDN reuse the response for a minute **without calling the server at all**, and may show a stale copy for 5 more minutes while they fetch a fresh one. This is the cheapest cache there is and it fits data that rarely changes.
- `Cache-Control: private, no-cache` for signed-in callers of `/paints`, because the body carries that user's marks; they always revalidate.
- `Vary: Authorization`, so a shared cache keeps the anonymous and the signed-in copy apart.
- Errors (400, 404) carry no `ETag` and no `Cache-Control`.

| Setting | Default | Meaning |
|---|---|---|
| `Caching:BrowserSeconds` | 60 | `max-age` for anonymous responses. |

How the web app uses this (TanStack Query `staleTime`, `keepPreviousData`, prefetch) is in [colorly-web/docs/state-management-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/state-management-strategy.md) and [../workflows/explore.md](../workflows/explore.md).

## 2. The server cache: browse pages of `GET /paints`

`ICatalogCache` wraps `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`), so handlers do not depend on the library and tests can swap it. `HybridCache` also gives **stampede protection**: when an entry is missing and many requests ask for it at once, one reads the database and the rest wait for that result. Every entry is tagged `catalog`, so one call drops them all.

A page of paints is kept only when **all** of these hold (`SearchPaintsQuery.IsCacheable`):

- It does not depend on the user: no `owned` or `favorite` filter.
- No free-text `q`. Every search term would be its own key with almost no repeats.
- `take` is 20 (the app's page size) and `skip` is a multiple of 20, so the keys are the pages a person scrolls through, not every offset.
- The page has at least one paint. An empty page (a made-up `category`) is returned but never kept, so requests for names that do not exist cannot add keys. (`ICatalogCache` takes a `shouldCache` predicate for this.)

Key: `paints:list:b={brandId}&bn={brand}&q=&c={category}&f={finish}&cf={colorFamily}&d={discontinued}&s={sort}&skip=…&take=…`, with the text filters trimmed and lowercased so `Matt` and `matt` share an entry. The number of keys is bounded by the filter combinations that really have paints, times the pages. There is no explicit memory limit; at a few thousand paints a page is a few kilobytes.

### A signed-in caller on a cached page

The page is cached once, for anonymous and signed-in callers alike. For a signed-in caller the handler then asks the database one cheap question, `sp_GetPaintFlags(userId, the page's paint ids)`, and marks each item `isFavorite` / `inExistences` on a copy. The cached page itself is never changed, so one user's marks cannot reach another (tested). An anonymous caller gets `null` marks. The browse screen therefore needs no separate "load all my favorites" call.

| Setting | Default | Meaning |
|---|---|---|
| `Caching:CatalogTtlSeconds` | 300 | How long the server keeps a page. |

The cached page types are `sealed` records marked `[ImmutableObject(true)]`, so `HybridCache` hands the same instance to every request instead of copying it.

### Invalidation

- **Created or edited through the API** (`POST /paints`, `PUT /paints/{id}`, which includes discontinuing and restoring): the handler calls `InvalidateAsync` after the database write. The next browse read goes to the database.
- **Imported by the catalog import**: the import runs in `Colorly.Functions`, a different process, which cannot clear the API's memory. The API clears it instead, once, the first time it reads an import as finished: `GET /admin/paints/imports/{id}` (the Admin screen polls it while the import runs) calls `InvalidateAsync` when the status becomes `Completed` or `Cancelled`, so Explore shows the new paints and brands right after the Admin sees "Completed" (`ImportCacheFlush` remembers which imports it already did). Cancelling an import clears it too. If nobody reads the import's status, entries still expire on their own (at most `CatalogTtlSeconds`).
- **Per instance**: with several API instances each has its own memory, so an edit clears the instance that handled it at once and the others at expiry. Redis removes that gap.
- **A change made directly in the database** is not seen until expiry. The integration tests rely on this to prove a read really comes from the cache.

If clearing fails the error is logged and entries expire on their own. If the cache itself fails (say Redis is down), the read goes straight to the database instead of failing; see [resiliency.md](resiliency.md).

## What is not cached, on purpose

- **Brands and a brand's categories** (`/explore/brands`, `/explore/brands/{id}`): about 2 ms, and the HTTP cache already stops most repeat calls. A server cache here added a layer and an invalidation path for no visible gain. A made-up brand id is a 404 from one cheap query and creates no cache entry.
- **Free-text search, other page sizes, unaligned offsets, empty pages**: see the rules above.
- **The user's own lists** (`/users/me/inventory`, `/users/me/favorite-paints`) and **`/paints` with `owned` or `favorite`**: per user, changed by every heart or add. They start from the user's own rows, so they are fast (5 to 10 ms) without a cache.
- **Paint detail, the feature flags, the brand dropdown, lookup, identify, recipes**: not measured as slow, or not shared.

## Why not the alternatives

- **ASP.NET Core output caching**: it caches whole responses by URL, so the signed-in marks (per user) would have to bypass it or be cached per user. Caching the data and marking it on top is simpler and safe.
- **Per-user caching of the personal lists**: they change on every add, remove and heart, so most entries would be invalidated before being read twice.
- **Caching in front of a search engine**: not applicable; text search is a SQL `LIKE` today (see [search-strategy.md](search-strategy.md)).

## Measured, and the limits of the numbers

The table at the top comes from throwaway tests (not committed) that call the stored procedures directly, warm (five calls discarded, then 30 to 50 timed), on SQL Server in a Docker container on a Mac, which is **much faster than the smallest Azure database** dev runs on (18 ms there was 11 seconds on dev). Use them to compare two versions, not to predict what a person waits. A cached read through the in-process test server averaged 0.1 to 0.5 ms. These are single-user timings, not a load test, and they leave out the network and TLS. Revisit if the catalog grows toward 30,000 paints: at that size the unfiltered list and text search are the slow reads, and the plan notes in [schema.md](../database/schema.md#explore-one-filter-function-three-lists) apply.

## Later: Redis

Add `Aspire.Hosting.Redis` to the AppHost and `Aspire.StackExchange.Redis.DistributedCaching` to the API (`builder.AddRedisDistributedCache("cache")`, only when the connection string is present). `HybridCache` then keeps a copy in Redis shared by all instances, with the in-memory copy in front. Do it when the API runs on more than one instance, or when the Functions import should clear the cache. Local development needs no Redis.

## Color match

The answers are not cached, the **catalog's colors** are: one entry with every paint's color (`CatalogColors`), read by color match, equivalents, harmonies, recipe conversion and mixes, which then compare in memory. It is cleared with the rest of the catalog when a paint changes.

## A load always finishes

`GetOrCreateAsync` does not pass the caller's cancellation to the load. On 2026-12-23 a list took longer than the app waits; each time the app gave up, the query was cancelled, nothing was cached and the next try started from zero. Now the first slow read is kept for whoever asks next.

## Not backend concerns

Recipe details and the user session are not server-cached: recipes are cached client-side by TanStack Query, and the session is the JWT ([../auth/authentication-strategy.md](../auth/authentication-strategy.md)).
