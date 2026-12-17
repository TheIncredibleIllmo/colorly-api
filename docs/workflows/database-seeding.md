# Workflow: Populate Paint Database (Admin/Setup)

Admin only. An Admin uploads a CSV of paints; the API splits it into batches on the `catalog-import` queue and an Azure Function imports them row by row. **A bad row never stops the import**: its line number and reason are recorded, and the other rows carry on. See [messaging.md](../architecture/messaging.md).

```mermaid
graph LR
    CSV["CSV File"]
    API["API<br/>POST /admin/paints/imports"]
    Queue["Service Bus Queue<br/>(catalog-import)"]
    Function["Azure Function<br/>(one batch)"]
    DB["SQL Server"]
    SearchIndex["Meilisearch<br/>'paints' index"]

    CSV -->|Admin uploads| API
    API -->|Create the import, one message per batch| Queue
    Queue -->|Triggers| Function
    Function -->|For each row: sp_UpsertPaint, then record the result| DB
    Function -->|Imported rows| SearchIndex
    Function -.->|Progress update| SignalR["SignalR<br/>(admin progress bar)"]
    API -->|GET /admin/paints/imports/id: counts and failed rows| DB
```

> **Current implementation:** the API publishes batches of up to 100 rows (fewer if a message would be too large) to the `catalog-import` queue, and `ImportCatalogBatchFunction` in `Colorly.Functions` imports them, one message at a time; locally both Service Bus and Functions run from the AppHost. There is no search indexing or progress event yet. The local emulator keeps nothing across restarts, so an import that is unfinished when the AppHost stops stays `Processing`; upload the file again, which updates rather than duplicates. Until sign-in exists, imports are recorded under a local development user.

## CSV format

UTF-8, first line is the header: `brand,name,brandCode,barcode,rgbR,rgbG,rgbB,finish,releasedYear`. The last two, `brandCode` and `barcode` may be empty. Brands are seeded by a migration ([schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column)); the import never creates one.

## What happens when something is wrong

| Problem | Result |
|---|---|
| The file isn't a readable CSV, or a column is missing from the header | The upload is rejected with `400`; nothing is imported |
| A row is invalid: unknown brand, empty or too long name, RGB outside 0–255, bad or duplicate barcode, unreadable number | That row is recorded as failed with the reason; all other rows are imported |
| A temporary failure (database or search unavailable) | The batch is retried. Importing a row twice is safe |
| The failure persists to the last delivery attempt | The affected rows are recorded as failed with the error, so the import still finishes |

**Checking the result:** `GET /api/v1/admin/paints/imports/{id}` returns the totals and every failed row with its reason. Fix those rows and upload a CSV with just them (keep the header). Line numbers then refer to the new file.

The import is `Completed` when succeeded + failed equals the total. If it stays `Processing`, check the queue's dead-letter queue.

## Implementation sketch (Azure Function, isolated worker)

```csharp
// Row numbers are assigned by the API when it splits the file.
public record CatalogImportBatchMessage(int ImportId, int BatchNumber, int TotalBatches, List<CatalogRow> Rows);

public class CatalogImportFunction(IDbConnection db, IMeilisearchClient search, ServiceHubContext hub,
                                   ILogger<CatalogImportFunction> log)
{
    private const int MaxDeliveries = 10; // the queue's MaxDeliveryCount

    [Function("ProcessCatalogBatch")]
    public async Task Run([ServiceBusTrigger("catalog-import")] ServiceBusReceivedMessage message, CancellationToken ct)
    {
        var batch = message.Body.ToObjectFromJson<CatalogImportBatchMessage>(new(JsonSerializerDefaults.Web))!;
        var lastAttempt = message.DeliveryCount >= MaxDeliveries;

        var brandIdByName = (await db.QueryAsync<BrandRow>(
                "sp_ListBrands", new { ActiveOnly = false }, commandType: CommandType.StoredProcedure))
            .ToDictionary(b => b.Name, b => b.Id, StringComparer.OrdinalIgnoreCase);

        var documents = new List<PaintDocument>();

        foreach (var row in batch.Rows)
        {
            string? error = null;
            try
            {
                // Checks lengths, numbers, RGB range and barcode check digit. Stored procedure parameters
                // cut long text silently, so lengths must be checked here.
                var paint = CatalogRowParser.Parse(row, brandIdByName); // throws InvalidRowException
                var paintId = await db.ExecuteScalarAsync<int>(
                    "sp_UpsertPaint", paint, commandType: CommandType.StoredProcedure);
                documents.Add(PaintDocument.FromSeed(paintId, paint));
            }
            catch (InvalidRowException ex) { error = ex.Message; }
            catch (SqlException ex) when (ex.Number is 2601 or 2627) { error = "Barcode or brand code already used by another paint."; }
            catch (Exception ex) when (lastAttempt) { error = $"Not imported after {MaxDeliveries} attempts: {ex.Message}"; }
            // Any other exception escapes, and Service Bus redelivers the batch.

            await db.ExecuteAsync("sp_SaveCatalogImportRow",
                new { batch.ImportId, row.RowNumber, BrandName = row.Brand, PaintName = row.Name, Error = error },
                commandType: CommandType.StoredProcedure);
        }

        try { await search.Index("paints").AddDocumentsAsync(documents, cancellationToken: ct); }
        catch (Exception ex) when (lastAttempt) { log.LogError(ex, "Import {ImportId}: indexing failed; run the search reindex", batch.ImportId); }

        await hub.Clients.Group("admin-import")
            .SendAsync("CatalogImportBatchProcessed", batch.ImportId, batch.BatchNumber, batch.TotalBatches, ct);
    }
}
```

`sp_UpsertPaint` (SQL in [schema.md](../database/schema.md#catalog-brands-paint-reads-and-import)) matches an existing paint on **brand + normalized brand code** when the row has a code (else brand + name), updates it instead of duplicating it, restores it if it was soft-deleted, and fills `BrandCode` and `Barcode`, which the [Existences scanner](../architecture/existences.md) needs.
