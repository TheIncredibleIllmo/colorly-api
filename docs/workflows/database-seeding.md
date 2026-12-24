# Workflow: Populate Paint Database (Admin/Setup)

Admin only. An Admin uploads a CSV of paints on the **Import** tab of the Admin dashboard (Admin in the top bar → Import, see [admin.md](admin.md)); the API splits it into batches on the `catalog-import` queue and an Azure Function imports them row by row. **A bad row never stops the import**: its line number and reason are recorded, and the other rows carry on. See [messaging.md](../architecture/messaging.md).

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

**Search:** each batch updates the search index with the paints it saved ([search-strategy.md](../architecture/search-strategy.md)); if the engine is down the batch still succeeds and an Admin reindexes later. **Not built yet:** a live progress bar ([realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/realtime-signalr.md)). [Equivalent paints](camera-color-match.md) are worked out later, when a user asks.

## CSV format

UTF-8 (a leading byte order mark is fine), at most 5 MB, first line is the header. Header names are not case sensitive. Only `brand` and `name` must be there; every other column may be left out of the file, or left empty in a line. **A column the import does not know is rejected** (the response lists the ones it knows), so a misspelled header cannot import a whole file without that data. An empty cell never erases a stored value.

| Column | Meaning |
|---|---|
| `brand` | Required. The brand's name as seeded, such as `Vallejo`. The import never creates a brand ([schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column)) |
| `name` | Required. The English name, up to 64 characters |
| `nameEs` | The Spanish name, when the brand gives one, up to 64 characters |
| `brandCode` | The brand's own product code (`70.951`). A paint with a code is matched on brand + code, so importing again updates it |
| `category` | The brand's range (`Model Color`, `Game Air`, `Auxiliary Products`), up to 64 characters |
| `hex` | The color as `#RRGGBB`. Or give `rgbR`, `rgbG` and `rgbB` (0 to 255), or both if they agree. **Leave the color empty for a clear product** (a varnish, a medium, a thinner): it is kept with no color and never appears as a color match or an equivalent |
| `barcode` | EAN-13, EAN-8, UPC-A or UPC-E. For Vallejo, AMMO, most AK and Green Stuff World paints and some Monument paints it may be left empty, see below |
| `finish` | Optional, up to 64 characters (Matt, Metallic). Explore's finish filter is empty without it |
| `releasedYear` | Optional, 1900 to next year |
| `volumeMl`, `packageCode` | The bottle, see below |

Brands are seeded by a migration; the import never creates one.

**The chart extractor** (the `colorly-extractor` repo, which reads Vallejo's PDF charts) writes `brand,category,brandCode,name,nameEs,hex,finish,volumeMl`, one CSV per range and a master `vallejo_all.csv`. The finish (Matte, Satin or Gloss) follows rules set in the extractor, not the charts; the volume is only filled where the charts' text states a size (Model Color and Model Air 18 ml, Liquid Metal 35 ml, a few auxiliary products), see the [extractor README](https://github.com/TheIncredibleIllmo/colorly-extractor/blob/main/README.md). It writes no barcode: for Vallejo the import works the barcode out from the code, and says so (below).

**Monument** has its own reader in the same repo (`python extractor.py --brand monument`), which writes `monument_all.csv` with the same columns plus `barcode`. The brand code is the full one printed on the bottle (`MPA-001`, `MPA-S01`, `MEA-001`, `MPAP-002`), not the short one on Monument's chart. Basing textures and the Metallic Medium have no color, so they are never offered as a match.

**AK** (3rd Generation) also has one (`python extractor.py --brand ak`), which writes `ak_all.csv` with those columns, Spanish names included. The brand code is the one on the bottle (`AK11233`), and the category is the type on its label (Standard, Intense, Pastel, Metallic, Ink, AFV Series, Figure Series, Air Series, …). Mediums, varnishes, cleaners and effects have no color.

**Green Stuff World** (`--brand gsw`) writes `gsw_all.csv` from the brand's paint brochure. The code is the four digits on the bottle, and the category is the type printed next to it (Acrylic Paints, Metal Paints, Colorshift, Wash Inks, Dipping Inks, …).

**Citadel** (`--brand citadel`) writes `citadel_all.csv` from a compiled list, because the brand's chart is a picture. The code is the short one on the pot (`21-27`), and the category is the range (Base, Layer, Shade, Dry, Contrast, Technical, Air, Spray). Shades sold in 18 and 24 ml take two lines. A few paints, mostly discontinued, have no code: they are matched on name and category.

**AMMO by Mig Jimenez** (`--brand ammo`) writes `ammo_all.csv` from the brand's ATOM guide and Ionic leaflet, Spanish names included. The code is the one on the bottle (`ATOM-20061`, `IONIC-0100`), and the category is the range (ATOM or Ionic). The brand's older A.MIG paints are not in it: the guide gives them no color.

### One line per bottle

A line describes one paint and **at most one of its bottles** (`barcode`, `volumeMl`, `packageCode`). Most paints come in one size, so most paints are one line, and `volumeMl` can stay empty. A paint sold in several sizes (primers, varnishes, thinners) takes one line per size, repeating the same `brand`, `name` and `brandCode` (the paint's own code, the one of the standard size), and giving each line its own size, barcode and, when the bottle prints a different code, `packageCode`:

```csv
brand,name,brandCode,barcode,rgbR,rgbG,rgbB,finish,releasedYear,category,volumeMl,packageCode
Vallejo,Black Primer,70.602,8429551706025,0,0,0,Matt,,Surface Primer,17,
Vallejo,Black Primer,70.602,8429551736022,0,0,0,Matt,,Surface Primer,60,73.602
Vallejo,Black Primer,70.602,,0,0,0,Matt,,Surface Primer,250,74.602
```

- `volumeMl` is a plain number of millilitres (`17`, `17.5`), not `17 ml`. A line with a bottle already stored for that barcode or size updates it; the paint's other bottles are never touched or removed.
- Keep the paint's `name` the same on every line, because each line also updates the paint.
- **Vallejo barcodes can be left blank.** For a Vallejo line without a `barcode`, the import computes Vallejo's EAN-13 from `packageCode` (else `brandCode`): `8429551` + the five digits of the code + the check digit, so `70.951` gives `8429551709514` and `74.602` gives `8429551746021`. These are stored as **derived** (`barcodeDerived: true`): a real barcode in the file always replaces one later, and a derived one never replaces a real one. Monument and AK have rules too, below. Other brands have no formula, so their barcodes come from the file.
- **Monument barcodes** follow the code only for the first range, `MPA-001` to `MPA-075`: `628504411` + the last two digits of the code + the check digit (UPC-A), so `MPA-001` gives `628504411018`. The import derives a blank one the same way, marked derived. It matches the eight bottles it was checked on (2026-12-23). Later ranges have barcodes with no relation to the code: leave them blank until a bottle is read. Such a paint is still found by its printed code.
- **AK barcodes** count up with the code, in blocks: `8435568` + (the last three digits of the code + the block's offset) + the check digit. The offset is 30233 for `AK11001` to `AK11236`, 30447 for `AK11237` to `AK11242`, 30663 for `AK11301` to `AK11375`, 30756 for `AK11381` to `AK11387`, 30666 for `AK11401` to `AK11440` and 30664 for `AK11801` to `AK11920`, so `AK11233` gives `8435568304666`. The import derives a blank one, marked derived. It matches the 26 barcodes it was checked on, near both ends of each block (2026-12-23). Other codes get none: the offset changes somewhere in `AK11376` to `AK11380`, and later products are unchecked.
- **AMMO barcodes** follow the code: `8432074` + the five digits of an ATOM code (`20061`), or `9` and the four digits of an Ionic one (`90100`), + the check digit, so `ATOM-20061` gives `8432074200611`. The import derives a blank one, marked derived. It matches the ten bottles it was checked on (2026-12-24). Sets get none.
- **Citadel barcodes** do not follow the code (`21-18`), and a pot may carry a different barcode than the one in a shop's list: Citadel has renumbered its pots over the years. Take them from a pot or a shop page that names the code, never from a formula. Importing a second real barcode for the same bottle **adds** it (`PaintOtherBarcodes`), and a scan finds the paint by either.
- **How far the formula can be trusted.** It matches every Vallejo barcode that could be found on retailer listings (checked 2026-12-17): `70.790` Liquid Silver 35 ml (`8429551707909`), `70.510` and `70.520` varnishes, `77.724` Metal Color Silver 32 ml (`8429551777247`), the `73.602` 60 ml and `74.602` 200 ml primers and Mecha Color `73.660`, besides the examples in the barcode guide. It is still not a published rule: a product could break it, in which case its derived barcode matches no bottle (a scan of the real one finds nothing) until an Admin or a later file gives the real one, which replaces the derived one.

## What happens when something is wrong

| Problem | Result |
|---|---|
| The file isn't a readable CSV, is over 5 MB, `brand` or `name` is missing from the header, or the header has a column the import doesn't know | The upload is rejected with `400`; nothing is imported |
| The upload comes from another website in a browser | Rejected with `403` |
| A row is invalid: unknown brand, empty or too long name, RGB outside 0–255, a color given half (some of `rgbR`, `rgbG`, `rgbB`) or a `hex` that disagrees with the RGB, bad or duplicate barcode, `volumeMl` that is not a number, unreadable number | That row is recorded as failed with the reason; all other rows are imported |
| A temporary database failure | The batch is retried. Importing a row twice is safe |
| Any other unexpected error on a row | The row is recorded as failed and the rest carry on |
| The failure persists to the last delivery attempt | The affected rows are recorded as failed with the error, so the import still finishes |

**Listing imports:** `GET /api/v1/admin/paints/imports?take=20` (1 to 50) returns the newest imports first with their status, counts, upload date and the email of the Admin who uploaded them (empty once that account is erased), without the failed rows. `skip` pages back to older imports.

**Checking the result:** `GET /api/v1/admin/paints/imports/{id}` returns the totals and every failed row with its reason. Fix those rows and upload a CSV with just them (keep the header). Line numbers then refer to the new file.

The import is `Completed` when succeeded + failed equals the total. If it stays `Processing`, check the queue's dead-letter queue.

**Cancelling:** `POST /api/v1/admin/paints/imports/{id}/cancel` stops the import and undoes it. While it runs, each row's change is written to an undo log (`CatalogImportChanges`) with how the paint and bottle looked before. The cancel marks the import cancelled, then restores from that log: paints and bottles the import created are deleted, ones it changed go back to their first stored state, and a created paint a user has already saved (favorite, Existences, shopping list, recipe, project or equivalency) is only marked deleted. Batches still on the queue find the import cancelled and change nothing. Rows that failed stay failed; every other row counts as `cancelledRows`. The status reads `Cancelling` until every row has reported, then `Cancelled`. Cancelling twice is harmless. The search index is updated for every paint touched.

## Cleaning up after the browser tests

The Playwright tests ([colorly-e2e](https://github.com/TheIncredibleIllmo/colorly-e2e)) create their own users, paints, brands, imports and recipes in the local database and leave them there. They show up in Explore (a category per run), in the search and in the Admin lists. `./scripts/purge-e2e-data.sh` removes them, and only them: it recognizes the names the tests use (users `e2e-*`, `painter-*`, `other-*`; brands `E2E Brand *`; paints with a code starting `E2E`, a category starting `E2E `, named `Bottles Paint *` or created by a test user; imports `paints-E2EI-*.csv`). With no argument it is a dry run that counts what would go; `--apply` deletes in one transaction, so a failure leaves everything as it was. It also says how many favorites, pots or recipe lines of a real user point at a test paint (those go too). Run Admin > Import > Rebuild search index afterwards. It works only on the SQL Server container the AppHost starts, never on a deployed database.

## Where the code is

| Part | File |
|---|---|
| Upload endpoint and batching | `Colorly.Api/Features/Admin/StartCatalogImport.cs`, `CatalogCsv.cs` |
| Queue message and retry limit (10 deliveries) | `Colorly.Core/CatalogImportMessages.cs` |
| Row rules and import | `Colorly.Core/CatalogImporter.cs`, `PaintFields.cs` |
| Vallejo's barcode formula, the barcode rules of Monument, AK, Green Stuff World and AMMO | `Colorly.Core/VallejoBarcodes.cs`, `MonumentBarcodes.cs`, `AkBarcodes.cs`, `GreenStuffWorldBarcodes.cs`, `AmmoBarcodes.cs` |
| Queue consumer | `Colorly.Functions/ImportCatalogBatchFunction.cs` |

`sp_UpsertPaint` (SQL in [schema.md](../database/schema.md#catalog-brands-paint-reads-and-import)) matches an existing paint on **brand + normalized brand code** when the row has a code (else brand + category + name, and a row with no category only meets paints with none), updates it instead of duplicating it, restores it if it was soft-deleted, and fills `BrandCode`, and adds or updates the line's bottle in `PaintPackages` (size, printed code, barcode), which the [Existences scanner](../architecture/existences.md) needs.
