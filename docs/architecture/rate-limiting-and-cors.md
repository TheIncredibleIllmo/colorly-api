# Rate limiting and CORS

Both are ASP.NET Core middleware inside the API, so no gateway is needed ([api-gateway.md](api-gateway.md)).

## Rate limiting

Code: `Common/RateLimiting/RateLimitSetup.cs`. Every limit is a sliding window. Over the limit, the answer is `429` with `Retry-After: 15`.

| Limit | Allows | Counted per | Applies to |
|---|---|---|---|
| General, signed in | 200 a minute | User | Every route together |
| General, signed out | 120 a minute | Address | Every route together |
| `match-color` | 20 a minute | User, or address when signed out | `POST /paints/match-color`, `/paints/suggest-mixes`, `GET /paints/{id}/harmonies` (each compares with the whole catalog) |
| `identify-paint` | 10 a minute | User | `POST /paints/identify` (one billed text reading per call) |
| `match-colors` | 60 a minute | User | `POST /paints/match-colors` (the color wheel and photo colors ask after every change; compared in memory) |
| `project-photo` | 12 a minute | User | `POST /projects/{id}/photos` |
| `avatar-upload` | 5 a minute | User | `POST /users/me/avatar` |
| `reindex` | 1 every 5 minutes | User | `POST /admin/search/reindex` |

- `/health` has no limit: Azure's own probes call it.
- The general limits do not run in Development: a laptop and the browser tests send everything from one address. Change them with `RateLimits:UserPerMinute` and `RateLimits:VisitorPerMinute`.
- **The visitor's address.** On App Service every connection comes from Azure's front end. The front end adds the real address as the last entry of `X-Forwarded-For`, and `AzureHosting.UseVisitorAddress` reads only that one, because a visitor can write the earlier ones. With Cloudflare in front that entry is one of Cloudflare's own addresses, and the visitor's is in `CF-Connecting-IP`. Anyone can send that header, so `CloudflareNetwork` believes it only when the request came from [Cloudflare's published ranges](https://www.cloudflare.com/ips/). An IPv6 visitor counts as their whole /64 network.
- The limiter runs before the permission check, so refused calls count too.
- The counters live in the API's memory. With more than one server, each would count on its own.

## Maximums per person

A script with a valid account could still fill the database slowly, so each list has a maximum (`Common/Limits/PersonalLimits.cs`): 5,000 favorites, 5,000 Existences, 500 recipes, 500 shopping list lines, 100 projects and 6 photos for each project. The stored procedures count and refuse; the API answers `409`. The whole catalog is about 2,000 paints, so nobody reaches them by using the app.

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
