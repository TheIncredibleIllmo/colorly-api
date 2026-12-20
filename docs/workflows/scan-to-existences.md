# Workflow: Scan a Paint into Existences

The phone-camera flow for adding a paint to the user's Existences (stock). Design and decisions: [existences.md](../architecture/existences.md). Like camera color-match, the live scanner only renders on phone-class devices; desktop uses manual entry (see [camera-color-match.md](camera-color-match.md#mobile-only-this-flow-never-renders-on-desktop) for the device check).

> **Current implementation:** the whole API is built: the barcode and brand-code lookup, the photo identify endpoint, and adding, removing and listing Existences. Lookup is open to anyone and tells a signed-in caller what they already own; identify and the Existences routes need [sign-in](sign-in-and-account.md). The web screens are not built. Identify needs a Document Intelligence resource ([azure-dev-resources.md](../devops/azure-dev-resources.md)); without one it answers 503.

## Path 1: barcode (decoded on the phone)

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App (scanner)
    participant Decoder as BarcodeDetector (native or WebAssembly)
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Existences → Scan
    App->>App: Load scanner code + .wasm (first use only), open rear camera
    loop A few times per second, inside the guide box
        App->>Decoder: detect(frame)
        Decoder-->>App: none yet
    end
    Decoder-->>App: EAN-13 "8429551709514"
    App->>App: Stop scanning, vibrate
    App->>API: GET /api/v1/paints/lookup?barcode=8429551709514
    API->>DB: EXEC sp_FindPaintByBarcode (normalized GTIN)
    alt Known barcode
        DB-->>API: Paint + the bottle that matched
        API-->>App: PaintDto (+ isInInventory, quantity, matchedVolumeMl)
        App->>User: Confirmation card: swatch · name · brand · category · brand code · size [Add]
        User->>App: Add
        App->>API: PUT /api/v1/users/me/inventory/{paintId}
        API->>DB: EXEC sp_AddToInventory (idempotent)
        API-->>App: 204
        App->>User: Row appears in Existences, scanner ready for the next pot
    else Unknown barcode
        API-->>App: 404 (API logs UnknownBarcodeScanned with the code only)
        App->>User: "We don't know this barcode yet — try Read code"
    end
```

A paint can be sold in several bottles, each with its own barcode (primers and auxiliary products: 17, 60 and 250 ml). The barcode identifies the **bottle**, and the card shows its size from `matchedVolumeMl` so the user can see they scanned the 60 ml one. The Existences list itself stays per paint: owning either size is owning the paint. See [schema.md](../database/schema.md#paint-packages-one-paint-several-bottles).

## Path 2: brand code (one photo, OCR on the server)

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App (scanner)
    participant API as .NET Backend
    participant DI as Azure AI Document Intelligence (prebuilt-read)
    participant DB as SQL Server

    User->>App: Read code (aims guide box at the printed code)
    App->>App: Capture one frame, crop to guide box, JPEG < 1 MB
    App->>API: POST /api/v1/paints/identify (multipart image)
    API->>DI: Analyze (prebuilt-read), Managed Identity
    DI-->>API: Text lines
    API->>API: Every word + adjacent-word pairs → normalized candidate tokens (no per-brand rules)
    API->>DB: EXEC sp_FindPaintsByBrandCode (tokens, preferred brand)
    DB-->>API: 0..n candidates
    API-->>App: { recognizedText, candidates[] } (photo discarded)
    alt One candidate
        App->>User: Confirmation card [Add]
    else Several
        App->>User: Pick one
    else None
        App->>User: Shows what was read + manual entry (brand + code, or search)
    end
```

A code printed on a bottle that differs from the paint's own code (the 60 ml primer says `73.602`, the paint is `70.602`) is matched too, through the bottle's `PackageCode`, and the candidate says which bottle it was (`matchedVolumeMl`, `matchedPackageCode`).

## Path 3: manual entry

Brand `Dropdown` + code field → `GET /api/v1/paints/lookup?brandId=&code=` → candidates → Add. Also reachable from the paint catalog: a paint's detail has **Add to Existences**.

## Managing the list

`/[locale]/existences` shows the paints the user owns, newest first, with the same filters as [Explore](explore.md#filters): `q`, `brandId`, `category`, `finish`, `colorFamily`, `discontinued`, `sort` (`name`, `code` or `color` instead of newest first), and `favorite` (`true` for only favorites, `false` for the others). The list is not cached.

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Opens Existences
    App->>API: GET /api/v1/users/me/inventory?skip=0&take=50 (+ the filters)
    API->>DB: EXEC sp_ListInventory
    API-->>App: Paints with swatch, brand code, category, finish, color family and isFavorite

    User->>App: Taps remove
    App->>App: Hides the row, shows Undo for 5 seconds
    App->>API: DELETE /api/v1/users/me/inventory/{paintId}
    API->>DB: EXEC sp_RemoveFromInventory
    API-->>App: 204
    opt Taps Undo
        App->>API: PUT /api/v1/users/me/inventory/{paintId}
    end
```

The heart on a row is the same [favorite](favorites.md) as everywhere else. Removing a paint from Existences leaves the favorite alone.

Adding a paint that doesn't exist, or was removed from the catalog, returns `404`. `take` goes from 1 to 100 (50 by default).

Covered by a P1 Playwright scenario that feeds a synthetic camera stream showing a rendered EAN-13 (see [testing-strategy.md](../testing/testing-strategy.md)).
