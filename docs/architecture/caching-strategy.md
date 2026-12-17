# Caching: Azure Cache for Redis

The main MVP doc's Performance section already lists *what's* cached and for how long; this doc is the missing implementation decision — *how* the backend actually talks to Redis, how cache keys are named, and what happens when the underlying data changes before the TTL expires.

## Decision: `IDistributedCache`, backed by `Microsoft.Extensions.Caching.StackExchangeRedis`

Not the raw `StackExchange.Redis` client directly — `IDistributedCache` is the ASP.NET Core-idiomatic abstraction (same DI-friendly, testable shape as everything else in [backend-architecture.md](backend-architecture.md)), and the Redis-backed implementation is a drop-in package with no loss of capability for what this project actually needs (simple get/set/expire, not Redis-specific features like pub/sub or sorted sets).

```csharp
// Program.cs
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("cache"); // injected by Aspire — see dotnet-aspire.md
});
```

## Update: paint search no longer goes through this cache

`SearchPaints.cs` now reads from Meilisearch, not SQL Server — see [search-strategy.md](search-strategy.md). Meilisearch's own index is already sub-10ms at this catalog's size, so caching in front of it traded a real (if small) staleness cost for no meaningful latency win, and the `paints:search:*` entries below were dropped rather than kept as a second, now-redundant layer in front of an already-fast index. The example and TTL table below now cover color-match only — this is the one thing that changed in an otherwise-unchanged doc.

## Cache key convention

`{domain}:{operation}:{param1}={value1}&{param2}={value2}`, lowercase, matching the namespacing already used for feature flags (`{Domain}.{FlagName}`, see [feature-flags.md](feature-flags.md)) and i18n message keys — one grep-able pattern across the whole project instead of three different ones:

```csharp
// Features/Paints/MatchColor.cs — Handler excerpt
public static class MatchColorHandler
{
    public static async Task<Result<IReadOnlyList<PaintMatchDto>>> Handle(MatchColorQuery query, IDbConnection db, IDistributedCache cache, CancellationToken ct)
    {
        var cacheKey = $"paints:match:r={query.R}&g={query.G}&b={query.B}&threshold={query.DeltaEThreshold}";

        var cached = await cache.GetStringAsync(cacheKey, ct);
        if (cached is not null)
            return Result<IReadOnlyList<PaintMatchDto>>.Success(JsonSerializer.Deserialize<List<PaintMatchDto>>(cached)!);

        var results = await db.QueryAsync<PaintMatchDto>(/* ... sp_FindEquivalentPaints ... */);

        await cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(results),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1) }, ct);

        return Result<IReadOnlyList<PaintMatchDto>>.Success(results.ToList());
    }
}
```

`System.Text.Json` for serialization — already a zero-add-on dependency (built into ASP.NET Core), no reason to add a binary serializer for cache payloads this small.

## What's cached, and the actual TTL

| Data | Key pattern | TTL | Handler |
|---|---|---|---|
| Color match results | `paints:match:r={r}&g={g}&b={b}&threshold={t}` | 1 hour | `MatchColor.cs` |

Paint search results are **not** in this table anymore — see the update note above.

Recipe details and the user session are **not** backend/Redis concerns — recipe details cache client-side via TanStack Query (see [../frontend/state-management-strategy.md](../frontend/state-management-strategy.md)), and the session is the JWT itself (see [../auth/authentication-strategy.md](../auth/authentication-strategy.md)). Redis is specifically for expensive, shared, anonymous-safe reads — not per-user data.

## Invalidation: TTL-only, no active invalidation for MVP

This whole section used to be about paint search cache invalidation (`paints:search:*` entries going stale for up to 24 hours after a catalog edit, accepted as a low-cost tradeoff rather than built out). That's moot now that paint search doesn't go through Redis at all — see the update note above. Meilisearch's own index is updated synchronously in the same `CreatePaint`/`UpdatePaint` handler that writes to SQL Server (see [search-strategy.md](search-strategy.md)), so there's no cache-staleness window to reason about for search results anymore; the index either reflects the edit immediately or it doesn't (a failed sync call), which is a sync-failure problem, not a cache-invalidation one.

Color-match results (the one thing still in this cache) need no invalidation story at all — the underlying paint catalog data they're computed from doesn't change per-request, and a 1-hour TTL is short enough that this was never a real question.

## Resiliency

Already covered, not repeated here: a cache failure falls back to hitting the database directly, not to a retry against the cache — see the Redis row in the "Where resiliency applies" table in [resiliency.md](resiliency.md).

## Local development

`builder.AddRedis("cache")` in the Aspire AppHost — already documented in [dotnet-aspire.md](dotnet-aspire.md), no separate local setup needed.
