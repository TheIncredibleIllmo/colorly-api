# Caching

How the backend keeps the catalog fast: what is cached, where, for how long, and what clears it. The main MVP doc's Performance section lists the goals; this is the implementation decision.

> **Current implementation:** built in `Colorly.Api/Common/Caching/`. The server cache is `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`), in memory per API instance. Redis as a shared second level is **not** wired: `HybridCache` uses an `IDistributedCache` automatically once one is registered, so adding Redis later is a registration, not a rewrite (see "Later: Redis"). Color-match results are not cached yet.

## What is cached

Only reads that are **the same for everyone**: the catalog. Nothing per-user is ever in the server cache.

| Data | Key | Cleared by |
|---|---|---|
| Every brand with paint and category counts (`GET /explore/brands`) | `explore:brands` | catalog edit, TTL |
| A brand's categories with counts and preview colors (`GET /explore/brands/{id}`) | `explore:brand:{id}` | catalog edit, TTL |
| A page of paints (`GET /paints`) | `paints:list:b={brandId}&bn={brand}&q=…&c=…&f=…&cf=…&d=…&s=…&skip=…&take=…` (filters trimmed and lowercased, so `Matt` and `matt` share an entry) | catalog edit, TTL |

Not cached, on purpose:

- **The user's own lists** (`/users/me/inventory`, `/users/me/favorite-paints`) and **any `/paints` request with `owned` or `favorite`**: they depend on one user and change on every heart or add. They are fast without a cache because every query starts from that user's rows (indexed by user id).
- **A brand id that does not exist**: the brand page checks the id against the cached brand list first, so a made-up id is a 404 without a database call and without creating a cache entry (no way to fill the cache with junk keys).
- **Errors** (400, 404): never cached, no `ETag`.

### A signed-in caller on a cached page

The page is cached once, for anonymous and signed-in callers alike. For a signed-in caller the handler then asks the database one cheap question, `sp_GetPaintFlags(userId, the page's paint ids)`, and marks each item `isFavorite` / `inExistences` on a copy. The cached page itself is never changed, so one user's marks cannot reach another. An anonymous caller gets `null` marks. The browse screen therefore needs no separate "load all my favorites" call to know which hearts to fill.

## How: `ICatalogCache` over `HybridCache`

```csharp
// Features/Explore/ListExploreBrands.cs
cache.GetOrCreateAsync("explore:brands", async innerCt => (await db.QueryAsync<ExploreBrandDto>(...)).ToArray(), ct);
```

- `ICatalogCache` (one interface, `GetOrCreateAsync` and `InvalidateAsync`) wraps `HybridCache`, so handlers do not depend on the library and tests can swap it.
- `HybridCache` gives **stampede protection**: when an entry is missing and 50 requests ask for it at once, one reads the database and the other 49 wait for that result.
- Every entry is tagged `catalog`. `InvalidateAsync` removes the tag, which drops all of them at once.
- The cached page types are `sealed` records marked `[ImmutableObject(true)]`, so `HybridCache` hands the same instance to every request instead of copying it.
- Values are `System.Text.Json`-serializable, which is what a Redis second level would need.

### Time to live

| Setting | Default | Meaning |
|---|---|---|
| `Caching:CatalogTtlSeconds` | 300 | How long the server keeps an entry. |
| `Caching:BrowserSeconds` | 60 | `max-age` sent to browsers and CDNs for anonymous responses. |

### Invalidation

- **Created or edited through the API** (`POST /paints`, `PUT /paints/{id}`, which includes discontinuing and restoring): the handler calls `InvalidateAsync` after the database write. The next read of anything in the catalog reads the database again.
- **Imported by the catalog import**: the import runs in `Colorly.Functions`, a different process, which cannot clear the API's memory. Imported paints show up when the entries expire (at most `CatalogTtlSeconds`, 5 minutes by default). This is accepted for now; the import is an Admin task, not a live edit. With Redis as a shared second level the Functions app could clear it too.
- **Per-instance**: with several API instances each has its own memory, so an edit clears the instance that handled it at once and the others at expiry. Redis removes that gap (below).
- **A change made directly in the database** (a hand-run script) is not seen until expiry. The integration tests rely on this to prove a read really comes from the cache.

If clearing fails the error is logged and entries simply expire on their own. If the cache itself fails (say Redis is down), the read goes straight to the database instead of failing; see [resiliency.md](resiliency.md).

## HTTP caching: the browser and the CDN

The server cache saves database work; HTTP caching saves the request. Every cacheable response is sent as JSON with:

- `ETag` (weak, a hash of the body). A client that sends `If-None-Match` with it gets `304 Not Modified` and no body while nothing changed.
- `Cache-Control: public, max-age=60, stale-while-revalidate=300` for anonymous callers: browsers and a CDN reuse the response for a minute without asking, and may show a stale copy for 5 more minutes while they fetch a fresh one.
- `Cache-Control: private, no-cache` for signed-in callers of `/paints`, because the body carries that user's marks; they always revalidate (still cheap: a 304).
- `Vary: Authorization`, so a shared cache keeps the anonymous and the signed-in copy apart.

How the web app uses this (TanStack Query `staleTime`, prefetch, keeping the previous page while the next loads) is in [../frontend/state-management-strategy.md](../frontend/state-management-strategy.md) and [../workflows/explore.md](../workflows/explore.md).

## Why not the alternatives

- **ASP.NET Core output caching**: it would cache whole responses by URL, but then the signed-in marks (per user) would have to bypass it or be cached per user. Caching the data and marking it on top is simpler and safe.
- **Per-user caching of the personal lists**: they change on every add, remove and heart, so most entries would be invalidated before being read twice.
- **Caching in front of a search engine**: not applicable; text search is a SQL `LIKE` over an indexed catalog today (see [search-strategy.md](search-strategy.md)). If Meilisearch is added it answers in milliseconds and this cache can be dropped for search.

## Measured

A throwaway test against a local SQL Server container with **30,000 paints** (far more than the real catalog, which is a few thousand) and the in-process test server: a first, uncached read took 44 to 126 ms for filtered pages and explore reads (the very first call, with start-up work, 815 ms), and a cached read averaged **0.1 to 0.5 ms**. This measures the server, not the network; a real request adds the network and TLS. It is not a load test.

## Later: Redis

Add `Aspire.Hosting.Redis` to the AppHost and `Aspire.StackExchange.Redis.DistributedCaching` to the API (`builder.AddRedisDistributedCache("cache")`, only when the connection string is present). `HybridCache` then keeps a copy in Redis shared by all instances, with the in-memory copy in front. Do it when the API runs on more than one instance, or when the Functions import should clear the cache. Local development needs no Redis.

## Color match

The color-match cache described in earlier versions of this doc (`paints:match:r={r}&g={g}&b={b}`, 1 hour) is **not built**: `POST /paints/match-color` reads the database each time. If it shows up in measurements, it goes through `ICatalogCache` with the same key convention: `{domain}:{operation}:{param}={value}&...`, lowercase.

## Not backend concerns

Recipe details and the user session are not server-cached: recipes are cached client-side by TanStack Query, and the session is the JWT ([../auth/authentication-strategy.md](../auth/authentication-strategy.md)).
