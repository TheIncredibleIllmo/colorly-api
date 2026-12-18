# Async Messaging: Azure Functions + Service Bus

Resolves pendings #12 ("Azure Functions, Azure Bus with queues are allowed").

## Where async messaging actually helps this MVP

Most of the MVP is synchronous request/response (search, color match, recipe CRUD) and stays that way — don't introduce a queue for something a direct API call already handles well. The concrete places async messaging earns its complexity:

| Use case | Trigger | Why async |
|---|---|---|
| ~~Recipe → target-brand conversion~~ | Not queued (decided 2026-12-18) | `GET /recipes/{id}/convert` answers synchronously: one stored procedure per ingredient, and a recipe has at most a few dozen. The user waits on the screen for the result, which is the case "What NOT to move to a queue" below describes. Queue it only if conversions grow past a few seconds |
| Paint catalog bulk seed/import (Workflow 3 in the original doc) | Queue message per CSV batch | Decouples upload from processing; a bad row is recorded and skipped without stopping the import, and a temporary failure retries only its batch ([../workflows/database-seeding.md](../workflows/database-seeding.md)) |

## Topology

```
API (endpoint → static handler)
   │  sends with a ServiceBusSender (Azure.Messaging.ServiceBus), e.g. CatalogImportSender
   ▼
Azure Service Bus Queue  (one queue per use case: catalog-import)
   │  triggers
   ▼
Azure Function (isolated worker, .NET 10)
   │  calls the same stored procedures via Dapper
   ▼
SQL Server
   │  progress and result
   ▼
GET /admin/paints/imports/{id} — the web app polls it
```

- **Queues, not topics**: each use case above has exactly one consumer type, so a plain Service Bus queue is sufficient — no need for topic/subscription fan-out complexity unless a second consumer for the same message shows up.
- **Azure Functions** (isolated worker model, Service Bus trigger) host the consumers rather than a long-running background service in the API process — this keeps the API's own scaling profile (fast, stateless, HTTP-bound) separate from the batch/queue workload's scaling profile (bursty batch work), and each can scale independently on Azure App Service / Consumption plan respectively.
- **Idempotency**: every message includes the source entity's ID and a version/timestamp; handlers upsert rather than insert-only, so an at-least-once redelivery (Service Bus's guarantee) doesn't double-process.

  ```csharp
  // Features/Admin/StartCatalogImport.cs — Handler excerpt: every batch is on the queue before the API answers 202
  await sender.SendAsync(CatalogCsv.Batches(command.Rows).Select(rows => new ImportCatalogBatch(importId, rows)), ct);
  ```

  Equivalent paints are not calculated on a queue. They are worked out when a user asks, by `sp_FindEquivalentPaints`, so adding, editing or importing a paint publishes nothing for them.

  **Sending.** A slice that queues work takes a small sender class around one `ServiceBusSender` (registered as a singleton with one `ServiceBusClient`). `CatalogImportSender` packs the batches into `ServiceBusMessageBatch`es, so an import of 3,000 rows is a few round trips, not one per batch. The body is the message record as JSON (`JsonSerializerOptions.Web`), and the Function reads it with the same options. The queue itself is declared by the AppHost (and later by Terraform), never by the API. Wolverine did this until 2026-12-18; see [backend-architecture.md](backend-architecture.md) for why it was removed.

  **Outbox: not built, and not needed yet.** The catalog import writes its `CatalogImports` row, then sends; if the send fails, the request fails, the row stays at `Processing`, and the Admin uploads the file again (the import is idempotent). No other write queues a message. When one does need "row written and message sent, or neither", build the plain pattern: the stored procedure inserts an `OutboxMessages` row in its own transaction, and a relay (a timer-triggered Function, or a hosted service in the API) sends pending rows and marks them sent. Consumers stay idempotent, so the relay may send a row twice.

  **Consumers.** Azure Functions (isolated worker) consume every queue. They scale on their own plan and keep queue work off the API.
- **Dead-lettering**: default Service Bus dead-letter queue per queue, with an alert wired into the [telemetry strategy](../observability/telemetry-strategy.md) so a stuck message surfaces instead of silently sitting in the DLQ.

## Local development

**Status:** the `catalog-import` queue is in use, run by the AppHost with the Service Bus emulator, Azurite and the Functions host (`func` must be installed). The API sends with `CatalogImportSender`; there is no outbox (see above).

The Service Bus emulator, run via .NET Aspire (`RunAsEmulator()`, see [dotnet-aspire.md](dotnet-aspire.md)), means the queue → function → DB path runs locally without a deployed namespace. If the emulator is too heavy on your machine, use a Basic-tier namespace in `dev` with per-developer queue names.

## What NOT to move to a queue

Anything the user is actively waiting on a response for in the UI (paint search, camera color match, viewing a recipe) stays a direct, synchronous API call. Queuing those would add latency and a whole new failure mode (message stuck, function cold-start) for no benefit — the [performance section of the main MVP doc](../general/colorly_mvp.md#performance) targets sub-200ms responses on those paths, which a queue hop would blow immediately.


## Open items

1. **Trace propagation.** The Service Bus SDK stamps the current trace context on each message it sends (`Diagnostic-Id`), and the Functions host continues the trace from it. Neither the API nor the Functions export OpenTelemetry yet (`ServiceDefaults` is empty), so this shows nowhere until the telemetry setup in [telemetry-strategy.md](../observability/telemetry-strategy.md#async-paths) is built: add the `Azure.Messaging.ServiceBus.*` activity sources to both, then check one import's trace in the Aspire dashboard.
2. **Import progress in the web app.** Poll `GET /api/v1/admin/paints/imports/{id}` every few seconds while it is `Processing`. An import is an Admin task of seconds to a minute, so a push channel (SignalR) is not worth its cost for it.
3. **Retry and dead-letter path (tested).** A batch that fails with a transient SQL error is handed back and redelivered (up to `MaxDeliveryCount`, 10); on the last delivery its rows are recorded as failed instead, so the import still completes. A message that fails on every delivery for another reason (it cannot be read) lands in the dead-letter queue after the tenth; its import stays at `Processing`, and the Admin uploads the file again. An import also completes when the API that accepted it has stopped, because every batch is queued before the 202. All of this is in `tests/Colorly.Api.IntegrationTests/Api/CatalogImportRobustnessTests.cs`. Still to build: the dead-letter alert from the telemetry strategy.
