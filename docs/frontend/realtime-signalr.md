# Real-Time Updates: SignalR

Resolves pendings #17 ("SignalR is an option in case we need real time updates on the FE").

> **Scope change (pendings #49):** real-time comments and the comment-notification bell were removed with the community features. SignalR stays, but only for the two background-job events below. The `CommentPosted`, `CommentRemoved` and `NotificationReceived` events and the per-recipe `recipe-{id}` groups no longer exist.

## Decision: SignalR, via Azure SignalR Service, for background-job updates only

Both remaining uses are "a job running somewhere else finished or made progress; tell the person who started it":

| Feature | Event | Sent to | Why real-time (vs. polling) |
|---|---|---|---|
| Recipe-to-brand conversion completion, when it's processed async via the Service Bus queue (behind the `RecipeConversion.AsyncViaQueue` flag, see [../architecture/messaging.md](../architecture/messaging.md)) | `RecipeConversionCompleted` | The user who requested it (`user-{oid}` group) | Avoids the frontend polling `GET /api/v1/recipes/{id}/convert` while a queued job runs |
| Catalog bulk-import progress (Admin only, see [../workflows/database-seeding.md](../workflows/database-seeding.md)) | `CatalogImportBatchProcessed` | Admins watching the import (`admin-import` group) | A live progress bar instead of a spinner with no feedback |

Plain WebSockets would mean hand-rolling connection management, reconnection/backoff and message framing that SignalR already solves, and **Azure SignalR Service** means the API and Functions don't hold persistent connections themselves (App Service and Consumption-plan Functions aren't built for that). Both senders push through the service SDK.

**Worth re-checking once the MVP is running:** both events are low-volume, and the async conversion path is itself behind a flag. If `RecipeConversion.AsyncViaQueue` stays off (conversion stays synchronous), the only remaining consumer is the Admin import progress bar, and simple polling of an import-status endpoint would be enough. At that point SignalR, its Azure resource and its client could be removed. Keep it for now because the async path is still a planned option.

## Architecture

```
Client (Next.js) ──WebSocket──▶ Azure SignalR Service ◀──REST (negotiate + send)── API / Azure Functions
```

- Clients connect to Azure SignalR Service, never directly to the API, for the real-time channel.
- Client-side: `@microsoft/signalr`, one hub connection per signed-in session, opened by the authenticated layout. There are no client-side "join group" calls: the hub adds each connection to its groups on connect.

## Setup sketch

```csharp
// Program.cs
builder.Services.AddSignalR().AddAzureSignalR();

app.MapHub<JobsHub>("/hubs/jobs");
```

```csharp
public class JobsHub : Hub
{
    // Every authenticated connection joins its own user-scoped group, so a background job can
    // reach the user who started it no matter which page they're on. Admins also join the
    // import-progress group.
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst("oid")?.Value;
        if (userId is not null) await Groups.AddToGroupAsync(Context.ConnectionId, $"user-{userId}");
        if (Context.User?.IsInRole("Admin") == true) await Groups.AddToGroupAsync(Context.ConnectionId, "admin-import");
        await base.OnConnectedAsync();
    }
}
```

```csharp
// Sent from the Azure Function that processes the recipe-conversion queue — see messaging.md.
// The Function uses the SignalR Service management SDK (it hosts no hub itself).
await hubContext.Clients.Group($"user-{message.RequestedBy}")
    .SendAsync("RecipeConversionCompleted", new { message.RecipeId, message.TargetBrandId });
```

```typescript
// lib/signalr.ts
import * as signalR from '@microsoft/signalr';
import { getSession } from 'next-auth/react';

export const jobsHub = new signalR.HubConnectionBuilder()
  .withUrl(`${process.env.NEXT_PUBLIC_API_URL}/hubs/jobs`, {
    // Called on initial connect AND on every automatic-reconnect attempt below — a long-lived hub
    // connection easily outlives a 15-minute access token, so this is what keeps it authenticated
    // across a token refresh without tearing the connection down. See
    // token-refresh-strategy.md for the shared getSession()/refresh path this joins.
    accessTokenFactory: async () => (await getSession())?.accessToken ?? '',
  })
  .withAutomaticReconnect()
  .build();
```

The hub URL is the **API's** origin (`NEXT_PUBLIC_API_URL`), not a relative path: the web app and the API are different hosts (`www.<domain>` and `api.<domain>`, see [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md)), and a relative `/hubs/jobs` would hit the web app.

```typescript
// features/recipes/hooks/useConversionListener.ts — mounted once in the authenticated layout
useEffect(() => {
  jobsHub.on('RecipeConversionCompleted', ({ recipeId }: { recipeId: number }) => {
    queryClient.invalidateQueries({ queryKey: ['recipe', recipeId, 'convert'] });
    showInfoToast('Your recipe conversion is ready'); // the result isn't otherwise visible if the user navigated away
  });
  return () => { jobsHub.off('RecipeConversionCompleted'); };
}, []);
```

## Local development: in-process by default, Azure SignalR opt-in

With no Azure SignalR connection string, the local API serves its hubs itself (`AddSignalR()`), so nothing in Azure is needed to start. To test the Azure path, set the connection string (User Secrets or the dev vault) and add `.AddAzureSignalR()` only then.

Because the dev instance is shared by every developer and the deployed dev API, give each local API its own application name so groups and messages don't cross-talk between machines:

```csharp
var signalR = builder.Services.AddSignalR();
if (!string.IsNullOrWhiteSpace(builder.Configuration["Azure:SignalR:ConnectionString"]))
    signalR.AddAzureSignalR(o =>
    o.ApplicationName = $"colorly-{Environment.UserName}"); // local only; the deployed dev API uses a fixed name (verify the option's behavior in the spike)
```

Automated tests do not connect to Azure SignalR; they use the in-process hub test server.

## What stays out of scope

Live presence, collaborative editing, comments and in-app notifications are all out: the product has no shared or social features (pendings #49). OS/browser push notifications reaching a closed tab are out too — the `user-{oid}` group only ever delivers to an open, connected session.
