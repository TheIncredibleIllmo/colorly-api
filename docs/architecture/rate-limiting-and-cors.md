# Rate Limiting & CORS

Both mechanisms were already named — [api-gateway.md](api-gateway.md) states they're handled "directly in the API via ASP.NET Core middleware," part of the reasoning for not adopting a gateway — but neither had an actual policy documented. This fills in both, since they're two lines of the same `Program.cs` setup, not two separate concerns worth splitting into different files.

## Rate limiting: `Microsoft.AspNetCore.RateLimiting`

Built into ASP.NET Core since .NET 7 — no third-party package, no Azure API Management (already ruled out in [api-gateway.md](api-gateway.md)). Partitioned by IP for anonymous requests, by user ID for authenticated ones, so one painter hammering the API doesn't also throttle every anonymous visitor sharing a NAT'd IP:

```csharp
// Program.cs
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    string PartitionKey(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst("oid")!.Value
            : context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    options.AddPolicy("default", context =>
        RateLimitPartition.GetSlidingWindowLimiter(PartitionKey(context), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 100,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,   // smooths the window instead of a hard reset every 60s
        }));

    // Stricter: MatchColor is the most compute-heavy endpoint (a stored-procedure ΔE scan
    // against 500+ paints per call, see database/schema.md) — a tighter limit specifically
    // here protects it from being the first thing that falls over under abuse.
    options.AddPolicy("match-color", context =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 4,
            }));

    // Avatar upload does real work per call (ImageSharp resize into two variants, two Blob Storage
    // writes — see user-avatar-storage.md) and accepts a multipart file up to 5MB; a low limit bounds
    // both the compute cost and the storage churn from someone re-uploading in a tight loop.
    // Paint identification sends one photo per call to Azure AI Document Intelligence (billed per
    // page) — see existences.md. Barcode lookups don't use this policy: they're decoded on the phone
    // and are a cheap indexed query, so "default" covers them.
    options.AddPolicy("identify-paint", context =>
        RateLimitPartition.GetSlidingWindowLimiter(PartitionKey(context), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
        }));

    options.AddPolicy("avatar-upload", context =>
        RateLimitPartition.GetSlidingWindowLimiter(PartitionKey(context), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
        }));

    // The search reindex endpoint (search-strategy.md) rebuilds the entire Meilisearch paints
    // index from scratch — a full catalog scan, not a per-item write. This is a break-glass admin
    // recovery tool, not something that should ever legitimately fire more than a couple of times
    // an hour, so the limit is deliberately closer to "prevent double-clicks" than "prevent abuse."
    options.AddPolicy("reindex", context =>
        RateLimitPartition.GetSlidingWindowLimiter(PartitionKey(context), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromMinutes(5),
            SegmentsPerWindow = 1,
        }));

    // Admin endpoints generally: a higher ceiling than "default," not an exemption — Admin is
    // still a bearer token that can be leaked or misused, so it gets more headroom for legitimate
    // bulk moderation/catalog work, not a bypass. Partitioned by user only (never IP): Admin
    // actions are always authenticated, so there's no anonymous case to also cover here.
    options.AddPolicy("admin", context =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: context.User.FindFirst("oid")!.Value,
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 4,
            }));
});
```

`"default"` is attached once, directly on the versioned route group itself (`EndpointExtensions.MapEndpoints()`, see [backend-architecture.md](backend-architecture.md#api-versioning-url-segment-via-aspversioninghttp)) via `.RequireRateLimiting("default")` — every route inherits it automatically, and a slice only needs its own `.RequireRateLimiting(...)` call when a *different* policy applies.

```csharp
// Individual slices override the group's "default" where a stricter (or admin) policy applies —
// each still maps a route relative to the group, per backend-architecture.md.
app.MapPost("/paints/match-color", ...).RequireRateLimiting("match-color");
app.MapPost("/users/me/avatar", ...).RequireRateLimiting("avatar-upload");
app.MapPost("/paints/identify", ...).RequireRateLimiting("identify-paint");
app.MapPost("/admin/search/reindex", ...).RequireRateLimiting("reindex");
app.MapPatch("/admin/users/{id}/role", ...).RequireRateLimiting("admin");
app.MapDelete("/admin/users/{id}", ...).RequireRateLimiting("admin");
```

| Policy | Limit | Partitioned by | Applies to |
|---|---|---|---|
| `default` | 100/min | User (authenticated) or IP | Every route not listed below — the versioned group's own baseline |
| `match-color` | 20/min | User when signed in, otherwise IP (built) | `POST /paints/match-color` |
| `avatar-upload` | 5/min | User or IP | `POST /users/me/avatar` |
| `identify-paint` | 10/min | User | `POST /paints/identify` (a billed OCR call per request) |
| `reindex` | 1 per 5 min | User or IP | `POST /admin/search/reindex` |
| `admin` | 300/min | User only | Every other `/admin/**` route (user and role management, paint catalog) |

Not every new endpoint from recent additions needs its own row — `GET /brands`, `GET`/`PUT`/`DELETE /users/me/favorite-paints`, `GET`/`PUT`/`DELETE /users/me/inventory`, `GET /paints/lookup`, `GET /recipes` (own list), `DELETE /recipes/{id}`, `PUT /recipes/{id}` are all read-or-cheap-write operations that the `default` policy already covers appropriately; a dedicated policy is reserved for routes with a real cost or abuse profile distinct from an ordinary CRUD call (a billed external call, a heavy compute/storage operation, or elevated-privilege access).

`SlidingWindowRateLimiter` over the simpler `FixedWindowRateLimiter` specifically to avoid the fixed-window edge case (a burst right at the boundary between two windows effectively doubling the real limit) — sliding window costs a little more memory per partition, which is a non-issue at this project's scale.

## CORS

> **Current implementation:** built in `Common/Cors/CorsSetup.cs`. The allowed origins come from the `Cors:AllowedOrigins` array in configuration; in Development `http://localhost:3000` (the local web app, with its port) is always added. Another local port goes in the same array. A wildcard, a trailing slash, a path or a missing scheme stops the API at start-up. Production allows only what is configured, so localhost is not allowed there. `UseCors` runs before sign-in, so a browser's preflight (which has no token) is answered, and `ETag` and `Retry-After` are exposed to the web app. The policy does not allow credentials: the bearer token is an `Authorization` header, not a cookie. The sketch below is the original design.

Explicit origin allowlist, not a wildcard — `AllowAnyOrigin()` is incompatible with credentialed requests (the bearer token) anyway, so it was never really an option:

```csharp
// Program.cs
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(
                "https://www.<domain>",                  // production web app — see devops/hosting-and-domain.md
                "https://dev.<domain>",                  // development web app
                "http://localhost:3000")                              // local dev — see architecture/dotnet-aspire.md
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});
```

**Testing on a phone:** a phone reaches the local API and web app through a Microsoft Dev Tunnel. Its web address is a new origin, so it goes in the Development user secrets, never in `appsettings`: `dotnet user-secrets set "Cors:AllowedOrigins:0" "https://<tunnel-id>-3000.<region>.devtunnels.ms" --project Colorly.Api`, then restart the AppHost. `http://localhost:3000` is already allowed in Development, so it needs no secret. The steps and the undo are in [colorly-web testing-on-a-phone.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/testing-on-a-phone.md).

There is no wildcard origin: PR preview deployments were a Vercel feature and the web app is hosted on Azure with fixed hostnames, so the allowlist is short and **environment-specific**, read from configuration: the Production API allows only `https://www.<domain>`; the Development API allows `https://dev.<domain>` and `http://localhost:3000`. `<domain>` is the GoDaddy domain; replace it when the domain is decided. Origin values must match exactly (scheme, host, no trailing slash), and API and web are same-site (`api.<domain>` and `www.<domain>`).
