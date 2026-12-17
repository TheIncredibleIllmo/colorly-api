# Workflow: Populate Paint Database (Admin/Setup)

Admin only. An Admin uploads a CSV of paints; the API splits it into batches on the `catalog-import` queue and an Azure Function imports them row by row. **A bad row never stops the import**: its line number and reason are recorded, and the other rows carry on. See [messaging.md](../architecture/messaging.md).

```mermaid
sequenceDiagram
    participant Admin
    participant API as .NET Backend
    participant Queue as Service Bus<br/>(catalog-import)
    participant Function as Azure Function
    participant DB as SQL Server

    Admin->>API: POST /api/v1/admin/paints/imports (CSV)
    API->>API: Read the file, check the header
    API->>DB: EXEC sp_CreateCatalogImport
    API->>Queue: One message per batch
    API-->>Admin: 202 { importId, totalRows }
    Queue->>Function: One batch at a time
    loop Each row
        Function->>DB: EXEC sp_UpsertPaint
        Function->>DB: EXEC sp_SaveCatalogImportRow (result)
    end
    Admin->>API: GET /api/v1/admin/paints/imports/{id}
    API->>DB: EXEC sp_GetCatalogImport
    API-->>Admin: Totals and failed rows
```

> **Current implementation:** built as drawn, and run locally by the AppHost. A batch is at most 100 rows or 192 KB. The local emulator keeps nothing across restarts, so an import that is unfinished when the AppHost stops stays `Processing`. Upload the file again, which updates rather than duplicates. Both import routes need the `Admin` role, and an import is recorded under the Admin who uploaded it.

**Not built yet:** search indexing ([search-strategy.md](../architecture/search-strategy.md)) and a live progress bar ([realtime-signalr.md](../frontend/realtime-signalr.md)). The import only fills the catalog. [Equivalent paints](camera-color-match.md) are worked out later, when a user asks.

## CSV format

UTF-8, at most 5 MB, first line is the header: `brand,name,brandCode,barcode,rgbR,rgbG,rgbB,finish,releasedYear,category`. The columns `brandCode`, `barcode`, `finish`, `releasedYear` and `category` may be empty. The `category` column (the brand's range, such as `Model Color`, up to 64 characters) may also be left out of the file altogether, so a file made before categories existed still imports. An empty cell never erases a stored value. Brands are seeded by a migration ([schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column)); the import never creates one.

## What happens when something is wrong

| Problem | Result |
|---|---|
| The file isn't a readable CSV, is over 5 MB, or a column is missing from the header | The upload is rejected with `400`; nothing is imported |
| The upload comes from another website in a browser | Rejected with `403` |
| A row is invalid: unknown brand, empty or too long name, RGB outside 0–255, bad or duplicate barcode, unreadable number | That row is recorded as failed with the reason; all other rows are imported |
| A temporary database failure | The batch is retried. Importing a row twice is safe |
| Any other unexpected error on a row | The row is recorded as failed and the rest carry on |
| The failure persists to the last delivery attempt | The affected rows are recorded as failed with the error, so the import still finishes |

**Checking the result:** `GET /api/v1/admin/paints/imports/{id}` returns the totals and every failed row with its reason. Fix those rows and upload a CSV with just them (keep the header). Line numbers then refer to the new file.

The import is `Completed` when succeeded + failed equals the total. If it stays `Processing`, check the queue's dead-letter queue.

## Where the code is

| Part | File |
|---|---|
| Upload endpoint and batching | `Colorly.Api/Features/Admin/StartCatalogImport.cs`, `CatalogCsv.cs` |
| Queue message and retry limit (10 deliveries) | `Colorly.Core/CatalogImportMessages.cs` |
| Row rules and import | `Colorly.Core/CatalogImporter.cs`, `PaintFields.cs` |
| Queue consumer | `Colorly.Functions/ImportCatalogBatchFunction.cs` |

`sp_UpsertPaint` (SQL in [schema.md](../database/schema.md#catalog-brands-paint-reads-and-import)) matches an existing paint on **brand + normalized brand code** when the row has a code (else brand + category + name, and a row with no category only meets paints with none), updates it instead of duplicating it, restores it if it was soft-deleted, and fills `BrandCode` and `Barcode`, which the [Existences scanner](../architecture/existences.md) needs.
