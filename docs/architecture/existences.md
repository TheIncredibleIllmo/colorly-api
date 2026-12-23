# Existences: Your Paint Stock, Filled by Scanning

New MVP feature (pendings #50). **Existences** is the list of paints a user owns: their personal stock ("existencias"). The phone camera works as a scanner: point it at a paint pot and Colorly identifies the paint from its **barcode** or from the **brand's own product code** printed on the label (usually on the front or back), then adds it to the list.

**Naming.** "Existences" (Spanish UI: "Existencias") is the name users see, and the route is `/[locale]/existences`. In code, the database and the API the feature is called **inventory** (`UserPaintInventory`, `Features/Inventory/`, `/api/v1/users/me/inventory`), which reads naturally to developers. Both names mean the same thing everywhere in these docs.

## What the user sees

The list shows one row per owned paint, newest added first. It can be filtered and sorted like [Explore](../workflows/explore.md#filters) (name or code, brand, category, finish, color family, available or discontinued, favorites only, sort by name, code or color):

```
┌──────────────────────────────────────┐
│ Existences                            │
├──────────────────────────────────────┤
│ ▥  Scan a paint                       │   scan panel: opens the scanner
│ [           Open scanner           ]  │
├──────────────────────────────────────┤
│ 37 paints you own                     │
│ ●  Mephiston Red               [♥][🗑]│   ● = color swatch from HexCode
│    Citadel · Base · 21-03             │   brand · category · brand code
│ ●  White                       [♡][🗑]│
│    Vallejo · Model Color · 70.951     │
└──────────────────────────────────────┘
```

(Paint names and codes in examples throughout these docs are illustrative; the real values come from the catalog import.)

- **At the top**: a scan panel that opens the barcode scanner. It is there with or without paints in the list. On desktop it offers a QR code to open the scanner on a phone, and manual entry.
- **Each row**: a color swatch filled with the paint's `HexCode`, the paint **name**, its **brand**, and its **brand code** (the manufacturer's product code, `Paints.BrandCode`).
- **Right side of the row**: two icon buttons, **favorite** (Lucide `heart`, filled when on, and then **remove** (`trash-2`). Favorite is the same favorite-paints list used everywhere else (see [schema.md](../database/schema.md#favorite-paints)): favoriting from Existences and from the paint catalog are the same action.
- Tapping a row opens the same paint detail `Sidebar`/`Dialog` as the catalog (equivalents in other brands included).
- Screen-level details (states, empty list, desktop) are in [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#11-existences--localeexistences-authenticated).

**One row per paint, with a count.** A paint is either in your Existences or not, and the row says how many pots you own (`Quantity`, 1 to 999, one by default): "1 Shiny Skin, 2 Off-White, 1 Khaki". Scanning a paint you already have says "Already in your Existences" and leaves the count alone; the list shows the count and lets the user change it (`PUT /users/me/inventory/{paintId}?quantity=N`).

**Scanning many pots.** `POST /users/me/inventory/{paintId}/adjust?delta=1` adds one pot each time and is counted in the database, so fast scans never lose one; `delta=-1` is the Undo. **Running low** (`PUT .../low?isLow=true`) marks a paint and puts it on the [shopping list](../workflows/shopping-list.md).

Paints can be added three ways: **scan** (phone), **type the code** (any device), or **"Add to Existences"** from a paint's detail in the catalog.

## Identifying a paint: three steps, cheapest first

```
Live camera ──► 1. Barcode (on the device, continuous) ──found──► lookup by barcode ──► confirm ──► add
                      │ no barcode / unknown barcode
                      ▼
               2. "Read code" (one photo → server OCR) ──► candidates by brand code ──► pick ──► add
                      │ nothing readable / no match
                      ▼
               3. Type it: brand + code, or search by name ─────────────────────────────► add
```

### 1. Barcode, decoded on the phone

Paint pots carry a retail barcode (EAN-13 in most of the world, UPC-A in North America, EAN-8 on very small pots). Decoding happens **in the browser**, continuously on the live camera feed, so a match is near-instant and costs nothing per scan.

| Option | Verdict |
|---|---|
| Native `BarcodeDetector` API | Fast and free, but **not available in iPhone Safari**: on iOS it sits behind an experimental flag that ordinary users never enable ([caniuse](https://caniuse.com/mdn-api_barcodedetector)). Chrome on Android supports it |
| **`barcode-detector` npm package** (ZXing compiled to WebAssembly, exposing the same `BarcodeDetector` API) ✅ | **Chosen.** One code path on every phone: use the native detector where it exists, the WebAssembly one elsewhere (iPhone). Widely used, maintained ([npm](https://npmjs.com/package/barcode-detector), [GitHub](https://www.Github.com/Sec-ant/barcode-detector)) |
| Upload frames to the server for decoding | Rejected: a network round trip and server cost per frame, for a problem the phone solves locally |

Implementation notes:

- Import the **ponyfill** entry (`barcode-detector/ponyfill`), not the polyfill, so nothing global is patched; prefer `globalThis.BarcodeDetector` when it exists and supports the formats.
- **Self-host the `.wasm` file** (copy it into `public/` at build time and point the library's `locateFile` hook at it). By default it downloads from the jsDelivr CDN, which the app's Content Security Policy doesn't allow and which would be a third party seeing every scanner session. WebAssembly compilation also needs `'wasm-unsafe-eval'` in the CSP's `script-src` (see [nextjs-framework.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/nextjs-framework.md#content-security-policy)).
- Load the scanner code and the `.wasm` file **only when the scanner opens** (dynamic `import()`), so the rest of the PWA doesn't pay for it.
- Restrict formats to `ean_13`, `ean_8`, `upc_a`, `upc_e`, and scan only the on-screen guide box, a few times per second; stop at the first successful read and give feedback (`navigator.vibrate` where supported, a short sound).
- The API **normalizes** the code before lookup: UPC-A becomes EAN-13 with a leading zero, UPC-E is expanded, and the check digit is verified. `PaintPackages.Barcode` stores the normalized value; a barcode belongs to one bottle (size) of a paint, not to the paint (see below).

`GET /api/v1/paints/lookup?barcode={code}` returns the paint, with the size of the bottle that was scanned (`matchedVolumeMl`), or 404. A 404 (a barcode the catalog doesn't know) drops the user to step 2 with a "We don't know this barcode yet — try reading the code" message, and the API logs a structured `UnknownBarcodeScanned` event with the code only (no user id) so an Admin can see which barcodes are missing from the catalog.

### 2. Brand code, read by OCR on the server

When there's no barcode, or the barcode is unknown, the user taps **Read code**, aims the guide box at the printed product code (Vallejo-style `70.951`, AK-style `AK11001`, etc.) and takes **one photo**. The app crops it to the guide box, re-encodes it as JPEG under 1 MB, and posts it to `POST /api/v1/paints/identify`. The API runs OCR, extracts code-like tokens, and looks them up.

| Option | Verdict |
|---|---|
| **Azure AI Document Intelligence, `prebuilt-read` model** ✅ | **Chosen.** Microsoft's recommended OCR service; accepts JPEG/PNG photos; accurate on small print. Called from the API with the App Service's Managed Identity (no key). Asynchronous under the hood (the .NET SDK waits for the result), so measured at about 2 seconds per photo from a laptop (2026-12-17). Free tier (F0): 4 MB per file and 500 pages a month, and a photo is one page, so about 500 reads a month free *(S0 price per 1,000 pages still to check)*. Images must be 50 to 10,000 pixels on each side; the API checks this and the 1 MB limit before sending |
| Azure AI Vision Image Analysis 4.0 "Read" | Rejected: **deprecated, retires on 25 September 2028**; Microsoft's migration guide points OCR users to Document Intelligence ([migration guide](https://learn.microsoft.com/azure/ai-services/computer-vision/migration-options)). Don't build a new feature on it |
| Tesseract.js on the phone (open source) | Free and offline, but a download of roughly 4 MB of English model data plus the WebAssembly engine, and weaker on small, curved, glossy print. **The fallback** if Document Intelligence's cost or online dependency becomes a problem; include it in the spike so the comparison is on real pots |
| Paid scanning SDKs (Scandit, Dynamsoft) | Commercial web SDKs with strong barcode reads on damaged or curved codes, and text capture for short codes. Licensed per year or per device. Consider only if the free barcode decoder's read rate disappoints on real pots |
| A Foundry multimodal model with structured output | **Not needed** ([foundry-vision-analysis.md](foundry-vision-analysis.md)): we only need the code as a lookup key, and the database does the identifying. A model adds cost, varying answers and yearly model upgrades for no gain in this job |

How text becomes paints — **the database does the identifying**, so there are no per-brand rules:

1. Document Intelligence returns the text lines it found (code, name, volume, lot number, warnings…).
2. The API turns them into **candidate tokens**: every word, plus every pair of adjacent words joined (so `70 951` also yields `70951`), each **normalized** the same way as the stored codes (upper case, spaces, dots and dashes removed). Tokens shorter than 3 characters are dropped; at most 300 are kept (a photo of a pot also reads the importer's sticker and the price tag, and 50 was too few to keep the code).
3. All candidates go to `sp_FindPaintsByBrandCode` in one call, which matches them against `Paints.BrandCodeNormalized` and the codes printed on a paint's bottles (`PaintPackages.PackageCodeNormalized`, such as the 60 ml primer's `73.602`). Text that isn't a product code ("17ML", a lot number) simply matches nothing. If a brand's name also appears in the text, that brand's matches rank first.
4. The response lists the candidates: one match → a confirmation card; several (two brands share a code) → the user picks; none → step 3 with the recognized text shown, so the user can see what was read.

**The photo is never stored**: it's processed in memory, sent to Document Intelligence, and discarded. Document Intelligence doesn't keep it either beyond processing *(confirm the data-retention statement for the service and region)*.

### 3. Manual entry (always available)

A brand `Dropdown` plus a code field (`GET /api/v1/paints/lookup?brandId=&code=`), or the normal paint search by name. This is the whole flow on desktop and on any device where the camera is unavailable or permission was refused.

**Free on-device reading on iPhone:** iOS (15 and later, A12 chip or newer) offers **Scan Text** (Live Text) in any text field, including fields in a web page: the user taps the code field, picks Scan Text, and points the camera at the code; recognition runs on the phone and fills the field. No code or library is needed on our side, so the code field gets a short hint ("On iPhone, tap the field and choose Scan Text"). Some Android keyboards have a similar feature, but it isn't universal *(verify on target devices)*.

## Phone-only scanner, like Match

The live scanner renders only on phone-class devices, for the same reason as camera color-match: a laptop webcam can't usefully be held against a paint pot (see [camera-color-match.md](../workflows/camera-color-match.md#mobile-only-this-flow-never-renders-on-desktop)). Desktop shows the Existences list with manual entry and a QR hand-off to open the scanner on a phone. The camera plumbing (rear camera, permission states, guide box) is shared with Match through `features/camera/`, and the scanner itself (`features/scanner/`) is also used by Match's "Scan pot" mode (see [folder-structure.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/folder-structure.md)).

## Data

Details and DDL in [schema.md](../database/schema.md#existences-the-users-paint-stock):

- **`Paints.BrandCode`** (renamed from `SKU`): the manufacturer's product code; **`Paints.BrandCodeNormalized`** (computed, indexed) for matching.
- **`PaintPackages`** (`PaintId`, `VolumeMl`, `PackageCode`, `Barcode`, `BarcodeDerived`): the bottles a paint is sold in. Most paints have one size, so the size only matters here, for matching a scanned barcode or a printed code to the right bottle. Primers and auxiliary products come in several (17, 60, 250 ml), each with its own barcode and often its own printed code. `Barcode` is normalized EAN/UPC, unique across all bottles. Details in [schema.md](../database/schema.md#paint-packages-one-paint-several-bottles). Existences stays one row per paint, whatever the size.
- **`UserPaintInventory`** (`UserId`, `PaintId`, `AddedAt`): one row per owned paint. Removing a paint is a hard delete (a list toggle, like favorites, not authored content). GDPR erasure deletes the user's rows.

**The catalog must carry barcodes and brand codes** for scanning to work, so the catalog import CSV gains `Barcode` and `BrandCode` columns, and `VolumeMl` and `PackageCode` for the bottle (see [database-seeding.md](../workflows/database-seeding.md)). For Vallejo the import can compute a blank barcode from the product code and marks it as derived until a bottle confirms it. **Open item:** where barcode data comes from. Brands don't publish one uniform list; options are brand or distributor catalogs, retailer data, and an Admin scanning pots with the Admin paint form (which accepts a scanned barcode). The `UnknownBarcodeScanned` log tells the Admin which ones real users are missing.

## API

Full contract in [api-contract.md](../api/api-contract.md):

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/paints/lookup?barcode=` | Paint by barcode, or 404 (built) |
| `GET /api/v1/paints/lookup?brandId=&code=` | Paints matching a typed brand code (0..n) |
| `POST /api/v1/paints/identify` | One photo → OCR → candidates (authenticated, rate-limited) |
| `GET /api/v1/users/me/inventory` | The user's Existences, newest first, paginated, each with `isFavorite` |
| `PUT /api/v1/users/me/inventory/{paintId}` | Add a paint (idempotent) |
| `DELETE /api/v1/users/me/inventory/{paintId}` | Remove a paint |

## Packages

- Web: `barcode-detector` (v3, ponyfill entry; it brings `zxing-wasm`) — pin in `package.json` and copy its `.wasm` into `public/` at build time *(verify the current major version)*.
- API: `Azure.AI.DocumentIntelligence` (`prebuilt-read`), added to `Directory.Packages.props` (see [dev-environment-standards.md](../devops/dev-environment-standards.md)).

## Cost, limits and security

- Barcode scanning and manual entry cost nothing per use. Only **Read code** calls a paid service, once per photo, behind its own rate limit (`identify-paint`, 10 per minute per user, see [rate-limiting-and-cors.md](rate-limiting-and-cors.md)) and a 1 MB image limit.
- Document Intelligence is a free-tier (F0) resource in `dev`, created by hand for now ([../devops/azure-dev-resources.md](../devops/azure-dev-resources.md)) and meant to move to a `document-intelligence/` Terraform module. The API reaches it with its Managed Identity (role **Cognitive Services User**), so there's no key to store; laptops use the developer's `az login` identity, like Key Vault.
- Only signed-in users can scan or add; lookups by barcode/code are public (they reveal only catalog data).

## Verify in the setup spike

1. Barcode read rate on real pots (curved labels, small EAN-8 codes) with the `barcode-detector` package on an iPhone and an Android phone, and the `.wasm` download size.
2. Document Intelligence accuracy on photographed brand codes, compared with Tesseract.js on the same ~50 pots, and the paid price. (Latency and the free allowance are measured above.)
3. Whether codes collide across the five brands (two brands using the same code), and how often OCR splits or merges a code (the adjacent-token joining handles a single split).
4. A source for barcode data for the initial catalog.
5. The CSP: `'wasm-unsafe-eval'` works in every target browser and nothing else is needed.
