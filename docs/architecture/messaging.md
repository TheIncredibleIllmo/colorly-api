# Async Messaging: Azure Functions + Service Bus

Resolves pendings #12 ("Azure Functions, Azure Bus with queues are allowed").

## Where async messaging actually helps this MVP

Most of the MVP is synchronous request/response (search, color match, recipe CRUD) and stays that way — don't introduce a queue for something a direct API call already handles well. The concrete places async messaging earns its complexity:

| Use case | Trigger | Why async |
|---|---|---|
| Recompute `PaintEquivalencies` after a new paint is added/edited | Queue message from the admin "add paint" command | ΔE2000 recomputation (`fn_DeltaE2000`) against 500+ paints is a batch job, not something the admin's HTTP request should block on |
| Recipe → target-brand conversion for a whole recipe with many ingredients | Queue message | Each ingredient's `sp_FindEquivalentPaints` call is already fast, but a recipe with a lot of ingredients plus notification-on-completion is a natural fit for fire-and-forget with a completion event over SignalR (see [../frontend/realtime-signalr.md](../frontend/realtime-signalr.md)) rather than holding the HTTP connection open |
| Paint catalog bulk seed/import (Workflow 3 in the original doc) | Queue message per CSV batch | Decouples upload from processing; a bad row is recorded and skipped without stopping the import, and a temporary failure retries only its batch ([../workflows/database-seeding.md](../workflows/database-seeding.md)) |

## Topology

```
API (Wolverine command handler)
   │  publishes message via IMessageBus (Wolverine's Azure Service Bus transport)
   ▼
Azure Service Bus Queue  (one queue per use case: paint-equivalency-recompute, recipe-conversion, catalog-import)
   │  triggers
   ▼
Azure Function (isolated worker, .NET 10)
   │  calls the same stored procedures via Dapper
   ▼
SQL Server
   │  on completion
   ▼
SignalR hub message → connected clients
```

- **Queues, not topics**: each use case above has exactly one consumer type, so a plain Service Bus queue is sufficient — no need for topic/subscription fan-out complexity unless a second consumer for the same message shows up.
- **Azure Functions** (isolated worker model, Service Bus trigger) host the consumers rather than a long-running background service in the API process — this keeps the API's own scaling profile (fast, stateless, HTTP-bound) separate from the batch/queue workload's scaling profile (CPU-bound on ΔE recomputation), and each can scale independently on Azure App Service / Consumption plan respectively.
- **Idempotency**: every message includes the source entity's ID and a version/timestamp; handlers upsert rather than insert-only, so an at-least-once redelivery (Service Bus's guarantee) doesn't double-process.

  ```csharp
  // Features/Paints/CreatePaint.cs — Handler excerpt (message publish)
  public record PaintEquivalencyRecomputeMessage(int PaintId, DateTimeOffset RequestedAt);

  public static class CreatePaintHandler
  {
      public static async Task<Result<int>> Handle(
          CreatePaintCommand command, IDbConnection db, IMessageBus bus, TimeProvider timeProvider, CancellationToken ct)
      {
          var paintId = /* ... sp_CreatePaint, see backend-architecture.md ... */;

          // RequestedAt comes from TimeProvider, never DateTime.UtcNow directly — see
          // backend-architecture.md ("Time: inject TimeProvider"). This is the one place in this
          // project's messaging a C# clock reading matters: a Service Bus message payload, not a
          // database row (those stay DB-generated via GETUTCDATE(), see database/schema.md).
          await bus.PublishAsync(new PaintEquivalencyRecomputeMessage(paintId, timeProvider.GetUtcNow()));

          return Result<int>.Success(paintId);
      }
  }
  ```

  The handler publishes through Wolverine's `IMessageBus` instead of holding a raw `ServiceBusSender`; the routing to a queue is configuration, in one place:

  ```csharp
  // Common/Wolverine/WolverineSetup.cs (addition) — package WolverineFx.AzureServiceBus
  opts.UseAzureServiceBus(config.GetConnectionString("servicebus")!)   // local dev: UseAzureServiceBusEmulator()
      .AutoProvision();

  opts.PublishMessage<PaintEquivalencyRecomputeMessage>().ToAzureServiceBusQueue("paint-equivalency-recompute");
  opts.PublishMessage<RecipeConversionMessage>().ToAzureServiceBusQueue("recipe-conversion");
  opts.PublishMessage<CatalogImportBatchMessage>().ToAzureServiceBusQueue("catalog-import");
  ```

  **Durable outbox (recommended, behind a spike).** With SQL Server message persistence (`opts.PersistMessagesWithSqlServer(...)`, package `WolverineFx.SqlServer`) Wolverine records an outgoing message in an outbox table and delivers it after the handler succeeds, so a crash between "row written" and "message sent" can't lose the message. The open question is atomicity with this project's data access: handlers write through Dapper stored procedures that manage their own transaction (see "Multi-statement consistency" in [../database/schema.md](../database/schema.md)), and Wolverine's tightest outbox integration is documented around EF Core and its own transaction. Until the spike confirms a Dapper-compatible way to enlist, treat delivery as at-least-once with idempotent consumers (the rule above already requires that), and don't claim exactly-once or atomic publish.

  **Consumers.** The Azure Functions consumers in the topology above are unchanged for the MVP; they read the JSON body Wolverine publishes. Wolverine can also host the consumers itself (`ListenToAzureServiceBusQueue("...")`), which would let the same handler model serve both sides and remove the Functions project. That consolidation is an **open decision**, to be made in the spike below, not part of this change.
- **Dead-lettering**: default Service Bus dead-letter queue per queue, with an alert wired into the [telemetry strategy](../observability/telemetry-strategy.md) so a stuck message surfaces instead of silently sitting in the DLQ.

## Local development

**Status:** the `catalog-import` queue is in use, run by the AppHost with the Service Bus emulator, Azurite and the Functions host (`func` must be installed). The equivalency and recipe-conversion queues are not built yet. Of the spike below, item 1 is answered (a Wolverine-published message is read by the Function as plain JSON) and item 4 is decided for now: Azure Functions are the consumers. Items 2 and 3 are open, so publishing is direct (`SendInline`), with no outbox.

The Service Bus emulator, run via .NET Aspire (`RunAsEmulator()`, see [dotnet-aspire.md](dotnet-aspire.md)), means the queue → function → DB path runs locally without a deployed namespace; the SignalR leg of the path uses the shared Azure SignalR instance in `dev` ([../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md)). If the emulator is too heavy on your machine, use a Basic-tier namespace in `dev` with per-developer queue names.

## What NOT to move to a queue

Anything the user is actively waiting on a response for in the UI (paint search, camera color match, viewing a recipe) stays a direct, synchronous API call. Queuing those would add latency and a whole new failure mode (message stuck, function cold-start) for no benefit — the [performance section of the main MVP doc](../general/colorly_mvp.md#performance) targets sub-200ms responses on those paths, which a queue hop would blow immediately.


## Wolverine spike checklist (before building any of the above)

Short, timeboxed, in a throwaway branch of the api repo. Each item is something the docs above assume but this doc set could not verify:

1. A Wolverine-published message arrives on a real (emulated) queue, and the Function consumer can deserialize its JSON body without Wolverine installed.
2. Whether a Dapper-based handler can participate in Wolverine's SQL Server outbox transaction, or the outbox is only best-effort ordering here.
3. `Diagnostic-Id` / trace context still propagates from the API request to the Function ([telemetry-strategy.md](../observability/telemetry-strategy.md#async-paths)) when the message comes from Wolverine.
4. Whether to keep Azure Functions as consumers or host them in a Wolverine listener.
