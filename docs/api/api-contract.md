# API Contract (OpenAPI Specification)

Moved out of the main MVP overview so API surface changes don't require touching the executive summary. Rendering/tooling for this spec is documented separately in [openapi-tooling.md](openapi-tooling.md) (Scalar, replacing Swashbuckle UI).

## Operational endpoints

`GET /health/live` and `GET /health/ready` are anonymous infrastructure endpoints (App Service probes, the CI deploy gate), not business API surface. They are not in the hand-written spec below, but the generated `/openapi/v1.json` includes them under the `Health` tag so Scalar can call them. Both return `{ "status", "checks": [{ "name", "status" }] }`; `/health/ready` returns 503 when a dependency is down. See [../observability/health-checks.md](../observability/health-checks.md).

## Versioning

**Implemented now, not deferred** — every route below is a `v1` route (`Asp.Versioning.Http`, URL-segment scheme; see [backend-architecture.md](../architecture/backend-architecture.md#api-versioning-url-segment-via-aspversioninghttp) for the `Program.cs`/`IEndpoint` mechanism). This replaces an earlier version of this doc that deferred versioning entirely ("unprefixed routes stay implicitly v1" — an informal convention with nothing actually enforcing it); the scaffolding now exists so a real `v2` costs adding a route, not retrofitting a versioning scheme onto a year of unprefixed paths.

- **URL segment, not a header or query string** — `/api/v1/paints`, matching the shape the original (pre-implementation) policy already committed to for a hypothetical `v2`. A version is the most visible, least surprising place for a REST consumer to see it, and it's what shows up directly in Scalar's docs and the frontend's generated `openapi-typescript` client without any extra client-side plumbing to read a custom header.
- **Every route documented below already includes `/v1/`** — this is the literal, current path, not a shorthand. Elsewhere in this doc set, a passing mention of an endpoint in prose (e.g., "self-service `DELETE /api/users/me`" in [authentication-strategy.md](../auth/authentication-strategy.md)) may omit the `/v1/` segment for brevity — those are informal references to the same endpoint documented here in full, not a second, unversioned route that also exists.
- **Additive-only within `v1`** still applies exactly as before: a new optional field, a new endpoint, or a new enum value ships without ceremony; renaming/removing a field, changing a field's type, or changing an endpoint's success/error shape is a breaking change. The difference versioning makes is *where* that breaking change goes: a new `v2` route is added (`/api/v2/{resource}`) with its own `AddOpenApi("v2")` document (see [openapi-tooling.md](openapi-tooling.md)) **alongside** the untouched `v1` route below, which keeps serving existing clients — not a `v2` folder replacing `v1` outright. `v1` is retired only once nothing (checked via [openapi-tooling.md](openapi-tooling.md#api-contract-drift-detection-cross-repo)'s contract-drift gate and, informally, usage telemetry) still calls it.
- This matters more than usual now that frontend and backend are [two independently-deployed repos](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo) — a breaking change shipping on the API side has to be something the frontend opts into by moving to `v2`, not something that silently changes under a live `v1` client's feet.

## Pagination

Every `skip`/`take` pair below is a thin passthrough to database-level paging — the API layer never fetches a full result set and slices it in memory. See ["Pagination" in schema.md](../database/schema.md#pagination-implemented-at-the-database-level-the-api-is-a-thin-passthrough) for why this is implemented as `OFFSET`/`FETCH` against an already-matching index rather than app-level slicing or cursor-based pagination.

## Caching of catalog reads

`GET /api/v1/paints`, `GET /api/v1/explore/brands` and `GET /api/v1/explore/brands/{id}` are the same for everyone, so they are sent with `ETag` and `Cache-Control`, and the server also keeps the browse pages of `/paints` (no free-text `q`, `take=20`, `skip` a multiple of 20, at least one paint) in memory ([caching-strategy.md](../architecture/caching-strategy.md)). An anonymous response is `public, max-age=60, stale-while-revalidate=300`; a signed-in response to `/paints` (it carries that user's `isFavorite` / `inExistences` marks) is `private, no-cache`. Both vary on `Authorization`. Send `If-None-Match` with the last ETag to get `304 Not Modified` and no body. The user's own lists (`/users/me/...`) are never cached. A catalog edit through the API shows at once on the server; a browser or CDN copy can be up to a minute old.

## Timestamps

Every `format: date-time` field below (`createdAt`, `deletedAt`, `savedAt`, etc.) is a **UTC ISO-8601 string** (`2026-01-15T14:30:00Z`) — the database only ever stores and returns UTC, never a localized or server-local time; see [schema.md](../database/schema.md#timestamps-always-utc-never-local-server-time). Converting to the viewer's local time for display is entirely a frontend concern.

## Key Endpoints

```yaml
/api/v1/paints:
  get:
    summary: Explore the catalog (also the third level of Explore: the paints of a brand's category)
    description: >-
      Anonymous. One page of active paints, filtered and sorted. All filters combine. The page is the same for everyone, so the server
      may cache it (browse pages only, see docs/architecture/caching-strategy.md) and a signed-in caller's isFavorite / inExistences marks are added on top;
      anonymous callers get null marks. An anonymous response carries an ETag and a short public Cache-Control; a signed-in one is
      private and always revalidated; send If-None-Match to get 304. The personal filters `owned` and `favorite` need a token (401 without one)
      and make the page personal, so it is not cached.
      Explore opens brands (GET /explore/brands), then a brand's categories (GET /explore/brands/{id}), then this list
      with brandId and category. Default order: brand, the brand's own order, brand code, name.
    parameters:
      - $ref: '#/components/parameters/PaintTextFilter'
      - name: brandId
        in: query
        description: Only this brand (Brands.Id from GET /explore/brands). Preferred over `brand`.
        schema:
          type: integer
          minimum: 1
      - name: brand
        in: query
        description: Only this brand, by name (Citadel, Vallejo, ...; matches Brands.Name, case ignored). Kept for callers that have the name.
        schema:
          type: string
          maxLength: 200
      - $ref: '#/components/parameters/PaintCategoryFilter'
      - $ref: '#/components/parameters/PaintFinishFilter'
      - $ref: '#/components/parameters/PaintColorFamilyFilter'
      - $ref: '#/components/parameters/PaintDiscontinuedFilter'
      - name: owned
        in: query
        description: Signed in only. true = only paints in my Existences, false = only the ones that are not.
        schema:
          type: boolean
      - name: favorite
        in: query
        description: Signed in only. true = only my favorites, false = only the paints I have not favorited.
        schema:
          type: boolean
      - $ref: '#/components/parameters/PaintSort'
      - name: skip
        in: query
        schema:
          type: integer
          minimum: 0
          default: 0
      - name: take
        in: query
        schema:
          type: integer
          minimum: 1
          maximum: 100
          default: 20
    responses:
      200:
        description: One page of paints with the total that pass the filters
        headers:
          ETag:
            schema:
              type: string
          Cache-Control:
            schema:
              type: string
              example: public, max-age=60, stale-while-revalidate=300
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaintListPageResponse'
      304:
        description: Not modified (the If-None-Match ETag is still current)
      400:
        description: A filter is invalid (unknown colorFamily or sort, text longer than 64, take outside 1-100, ...)
      401:
        description: owned or favorite was sent without a token
  post:
    summary: Create a paint (Admin only)
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/CreatePaintRequest'
    responses:
      201:
        description: Paint created
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaintWithPackagesDto'
      400:
        description: Invalid field, unknown brand, or unreadable body
      409:
        description: The brand code, a barcode of any package, or (without a brand code) name in the same category is already taken

/api/v1/paints/{id}:
  get:
    summary: Get a single paint's detail, including its 5 closest equivalents in other brands
    description: Backs screen 1's paint detail Sidebar/Dialog in colorly-web/docs/mvp-mockup-spec.md. Equivalents are worked out when the detail is requested — see docs/workflows/paint-browse-and-detail.md.
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    responses:
      200:
        description: Paint detail
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaintDetailDto'
      404:
        description: Paint doesn't exist or was removed
  put:
    summary: Edit a paint, including discontinuing/restoring it (Admin only)
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/UpdatePaintRequest'
    responses:
      200:
        description: Paint updated
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaintWithPackagesDto'
      400:
        description: Invalid field, unknown brand, or unreadable body
      404:
        description: Paint doesn't exist or was removed
      409:
        description: The brand code, a barcode of any package, or (without a brand code) name is already taken

/api/v1/brands:
  get:
    summary: List active brands (for dropdowns — create/edit paint, recipe ingredient brand filter, recipe conversion target)
    description: Reads vw_ActiveBrands, filtered to IsActive = 1. See docs/database/schema.md ("Why a Brands table").
    responses:
      200:
        description: List of brands
        content:
          application/json:
            schema:
              type: array
              items:
                $ref: '#/components/schemas/BrandDto'

/api/v1/brands/{id}/categories:
  get:
    summary: The categories (ranges) a brand's paints are in, for the category filter and the paint form's suggestions
    description: Anonymous. The distinct, non-empty Category values of the brand's active paints, sorted by name; an empty list if the brand has none. A brand that exists but is retired still lists its own. An id that is not a brand is 404. See docs/database/schema.md ("Paint category").
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    responses:
      200:
        description: Category names
        content:
          application/json:
            schema:
              type: array
              items:
                type: string
                example: Model Color
      404:
        description: No such brand

/api/v1/explore/brands:
  get:
    summary: Every brand with its paint and category counts (Explore, first level)
    description: Anonymous, reused by browsers and a CDN (ETag, short public Cache-Control); read from the database each time it reaches the server (about 2 ms). Includes brands that have no paints yet (counts 0). See docs/workflows/explore.md.
    responses:
      200:
        description: Brands by name
        content:
          application/json:
            schema:
              type: array
              items:
                $ref: '#/components/schemas/ExploreBrandDto'
      304:
        description: Not modified

/api/v1/explore/brands/{id}:
  get:
    summary: A brand and its categories with counts and preview colors (Explore, second level)
    description: Anonymous, cached like the brand list. Paints without a category are not listed here; they are in the brand's own paintCount and in GET /paints?brandId=. Open a category with GET /paints?brandId=&category=.
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    responses:
      200:
        description: The brand and its categories by name
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/ExploreBrandPageDto'
      304:
        description: Not modified
      404:
        description: No such brand

/api/v1/paints/lookup:
  get:
    summary: Find a paint by barcode, or paints by brand code (Existences scanner and manual entry)
    description: 'Exactly one mode per call — barcode, or brandId + code. Each result says whether it''s already in the caller''s Existences. Any of a paint''s barcodes finds it, older ones too. An unknown barcode returns 404 and logs an UnknownBarcodeScanned event (the code only). See docs/architecture/existences.md.'
    parameters:
      - name: barcode
        in: query
        description: EAN-13, EAN-8, UPC-A or UPC-E as decoded; normalized server-side
        schema:
          type: string
      - name: brandId
        in: query
        schema:
          type: integer
      - name: code
        in: query
        description: The brand's product code as typed; normalized server-side (case, spaces, dots, dashes ignored)
        schema:
          type: string
    responses:
      200:
        description: Matching paints — exactly one for a barcode, 0..10 for a brand code
        content:
          application/json:
            schema:
              type: array
              items:
                $ref: '#/components/schemas/PaintScanResultDto'
      400:
        description: Neither or both modes given, a brand code without a brand (or the reverse), a code with no letters or digits, or an invalid barcode (bad check digit)
      404:
        description: Unknown barcode

/api/v1/paints/identify:
  post:
    summary: Identify a paint from one photo of its printed brand code (OCR)
    description: Multipart upload of one JPEG/PNG (max 1 MB, cropped to the scanner's guide box). The API sends it to Azure AI Document Intelligence (prebuilt-read), turns every word (and adjacent pairs) into normalized candidate tokens, and returns the paints whose brand code matches one of them. The photo is never stored. Rate-limited (identify-paint policy) because each call is billed. See docs/architecture/existences.md.
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        multipart/form-data:
          schema:
            type: object
            required: [image]
            properties:
              image:
                type: string
                format: binary
    responses:
      200:
        description: What was read and the candidate paints (possibly none)
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaintIdentifyResponse'
      400:
        description: Not a JPEG or PNG, over 1 MB, or not between 50 and 10,000 pixels on each side
      401:
        description: Not signed in
      429:
        description: Rate limit reached (10 a minute per user)
      503:
        description: Reading is not available (no Document Intelligence resource configured, or it could not be reached). Barcode and manual lookup still work

/api/v1/paints/match-color:
  post:
    summary: The closest paints to a color, across all brands
    security:
      - entraId: [access_as_user]
    description: Returns 10 of the nearest paints, closest first, however far they are, each brand's nearest before any brand's second. matchQuality is PoorMatch above ΔE 5. See docs/workflows/camera-color-match.md.
    requestBody:
      required: true
      content:
        application/json:
          schema:
            type: object
            required: [r, g, b]
            properties:
              r:
                type: integer
                minimum: 0
                maximum: 255
              g:
                type: integer
                minimum: 0
                maximum: 255
              b:
                type: integer
                minimum: 0
                maximum: 255
    responses:
      200:
        description: Closest paints
        content:
          application/json:
            schema:
              type: array
              maxItems: 10
              items:
                $ref: '#/components/schemas/PaintMatchDto'
      400:
        description: A channel is missing or outside 0-255
      429:
        description: Rate limit reached (20 a minute per user)

/api/v1/paints/mix:
  post:
    summary: The color two to six paints give together
    description: "Body { paints: [{ paintId, parts }] }: 2 to 6 different paints, 1 to 20 parts each. An estimate, see docs/workflows/color-ideas.md."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ hexCode, closest: PaintMatchDto[] }"
      400:
        description: A paint does not exist or has no color, or the number of paints or parts is out of range

/api/v1/paints/suggest-mixes:
  post:
    summary: How to reach a color with paints you own
    description: "Body { r, g, b }, as match-color. A mix is offered only when it comes closer than the closest paint alone. See docs/workflows/color-ideas.md."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ single: PaintMatchDto or null, mixes: [{ paints: [{ paintId, brand, brandCode, name, nameEs, hexCode, parts, ratio }], resultHex, deltaE }] }, at most 5 mixes, best first"
      400:
        description: A channel is missing or outside 0-255
      429:
        description: Shares the match-color limit (20 a minute)

/api/v1/paints/match-colors:
  post:
    summary: The closest paints to each color of a palette
    description: "Body { colors: ['#RRGGBB'], ownedOnly, brandId, take }: 1 to 12 colors, take 1 to 5 (default 3). Used by the color wheel and by the colors picked on a project photo. See docs/workflows/color-ideas.md."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "[{ hexCode, matches: PaintMatchDto[] }], in the order sent, nearest paint first"
      400:
        description: No colors, too many, or one that is not #RRGGBB
      429:
        description: More than 60 a minute

/api/v1/paints/{id}/harmonies:
  get:
    summary: Paints for the shadow, the highlight and the contrasting colors of a paint
    description: Open to anyone. With owned=true it looks only in the caller's Existences. A paint with no color gives an empty list. See docs/workflows/color-ideas.md.
    parameters:
      - name: owned
        in: query
        schema:
          type: boolean
          default: false
    responses:
      200:
        description: "[{ kind: Shadow, Highlight, Complementary or Triadic, targetHex, matches: PaintMatchDto[] (at most 3) }]"
      401:
        description: owned=true without signing in
      404:
        description: The paint does not exist
      429:
        description: Shares the match-color limit (20 a minute)

/api/v1/recipes:
  post:
    summary: Create a new paint recipe (private to its owner)
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/CreateRecipeRequest'
    responses:
      201:
        description: Recipe created
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/RecipeDto'
      400:
        description: Validation failed — ratios must add up to 1.0 (at most two decimals each), 1 to 20 ingredients with distinct order, name up to 128 characters, description up to 1,024, every paint must exist
  get:
    summary: List the caller's own recipes, newest first, paginated
    description: Recipes are private (pendings #49) — this endpoint only ever returns the caller's own recipes, read from SQL Server via sp_ListUserRecipes (no search index). There is no endpoint that lists other users' recipes. See docs/database/schema.md ("Recipe visibility").
    security:
      - entraId: [access_as_user]
    parameters:
      - name: skip
        in: query
        schema:
          type: integer
          default: 0
      - name: take
        in: query
        schema:
          type: integer
          default: 20
    responses:
      200:
        description: Paginated own recipes
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaginatedRecipeResponse'

/api/v1/recipes/{id}:
  get:
    summary: Get one of your own recipes by ID
    description: 'Visibility rule: owner only (an Admin can read any recipe for support). Someone else''s recipe returns 404 — not 403 — so a guessed/enumerated ID can''t confirm a recipe exists. See docs/database/schema.md ("Recipe visibility").'
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    responses:
      200:
        description: Recipe detail
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/RecipeDto'
      404:
        description: Recipe doesn't exist, was removed, or belongs to someone else
  put:
    summary: Update your own recipe (name, description, ingredients)
    description: Owner only — an Admin does not get an edit override. Someone else's recipe returns 404, same as GET.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/UpdateRecipeRequest'
    responses:
      200:
        description: Recipe updated
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/RecipeDto'
      400:
        description: Validation failed — same rules as create
      404:
        description: Recipe doesn't exist or belongs to someone else
  delete:
    summary: Delete your own recipe (soft delete)
    description: Owner only. Sets PaintRecipes.IsDeleted = 1. See docs/database/schema.md ("Soft-delete audit").
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    responses:
      204:
        description: Recipe deleted
      404:
        description: Recipe doesn't exist or belongs to someone else

/api/v1/recipes/{id}/convert:
  get:
    summary: Convert your recipe to a target paint brand
    security:
      - entraId: [access_as_user]
    description: 'Owner only, even for an Admin; someone else''s recipe is 404. Reads and computes, saves nothing: to keep the result the client posts it to POST /api/v1/recipes. Each ingredient gets the nearest paint of the target brand by ΔE2000, however far; a distant one is marked PoorMatch and the target brand having no paints leaves equivalentPaint null. Behind the RecipeConversion.Enabled feature flag (503 when off). targetBrandId replaces the previous hardcoded targetBrand string enum — see docs/database/schema.md ("Why a Brands table") for why a free-standing enum was replaced by a real Brands table; the frontend populates this selector from GET /api/v1/brands rather than a compiled-in list.'
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
      - name: targetBrandId
        in: query
        required: true
        description: A Brands.Id from GET /api/v1/brands (an active brand)
        schema:
          type: integer
    responses:
      200:
        description: Converted recipe with equivalencies
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/ConvertedRecipeDto'
      400:
        description: targetBrandId missing, unknown, or a retired brand
      404:
        description: Recipe doesn't exist, was removed, or belongs to someone else
      503:
        description: Conversion is switched off (feature flag RecipeConversion.Enabled)

/api/v1/users/me/avatar:
  post:
    summary: Upload a profile photo
    description: Multipart form upload. Server generates 'sm' (64x64) and 'md' (256x256) WebP variants and stores them in Azure Blob Storage; the previous photo's blobs are deleted, not retained. See docs/architecture/user-avatar-storage.md.
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        multipart/form-data:
          schema:
            type: object
            required: [file]
            properties:
              file:
                type: string
                format: binary
    responses:
      200:
        description: Photo uploaded
        content:
          application/json:
            schema:
              type: object
              properties:
                avatarUrlSmall:
                  type: string
                avatarUrlMedium:
                  type: string
      400:
        description: File too large/small, wrong type, or below minimum dimensions — see docs/architecture/user-avatar-storage.md ("Validation limits")

/api/v1/admin/search/reindex:
  post:
    summary: Rebuild the Meilisearch paint index from the database (Admin only — recovery tool)
    description: >
      Empties the index and re-adds every active paint, then answers with how many it indexed. While it runs, text searches
      use SQL. One call per 5 minutes. See docs/architecture/search-strategy.md.
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: The index was rebuilt
        content:
          application/json:
            schema:
              type: object
              properties:
                indexed:
                  type: integer
      429:
        description: Called again within 5 minutes
      503:
        description: Search is not configured, or the engine cannot be reached

/api/v1/admin/paints/imports:
  post:
    summary: Import paints from a CSV file (Admin only)
    description: Creates the import and queues it in batches. A bad row does not stop the import; check the result with the GET below. CSV format in docs/workflows/database-seeding.md. The file limit is 5 MB.
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        multipart/form-data:
          schema:
            type: object
            required: [file]
            properties:
              file:
                type: string
                format: binary
    responses:
      202:
        description: Import queued
        content:
          application/json:
            schema:
              type: object
              properties:
                importId:
                  type: integer
                totalRows:
                  type: integer
      400:
        description: Not a readable CSV, or a column is missing from the header

/api/v1/admin/paints/imports:
  get:
    summary: The newest catalog imports with their progress and who uploaded them (Admin only)
    parameters:
      - name: take
        in: query
        description: 1 to 50, default 20
      - name: skip
        in: query
        description: How many of the newest imports to leave out, to page back to older ones. 0 or more, default 0
    responses:
      200:
        description: Array of the same shape as one import, newest first, with an empty errors list

/api/v1/admin/paints/imports/count:
  get:
    summary: How many catalog imports there are, so the list can show "Page 1 of N" (Admin only)
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: The number of imports
        content:
          application/json:
            schema:
              type: object
              properties:
                total:
                  type: integer

/api/v1/admin/paints/imports/{id}:
  get:
    summary: Import progress and failed rows (Admin only)
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
    responses:
      200:
        description: Totals, plus one entry per failed row
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/CatalogImportDto'
      404:
        description: No such import

/api/v1/admin/paints/{id}:
  delete:
    summary: Soft-delete a paint (Admin only)
    description: >
      Marks the paint deleted. The row stays (a purge comes later), so it leaves every list, the search, the
      barcode lookup and the edit route, and nothing of a user's (favorites, Existences, recipes) is lost. Its bottles
      keep their barcodes, so a new paint cannot take them. 404 when the paint does not exist or is already deleted.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
          minimum: 1
    responses:
      204:
        description: Deleted
      404:
        description: No such paint, or already deleted

/api/v1/admin/paints/delete:
  post:
    summary: Soft-delete several paints (Admin only)
    description: >
      Same rules as the single delete, for 1 to 200 ids at once. Answers which paints were deleted now and which
      were not (unknown ids and paints already deleted), so the screen can say so.
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        application/json:
          schema:
            type: object
            required: [ids]
            properties:
              ids:
                type: array
                minItems: 1
                maxItems: 200
                items:
                  type: integer
                  minimum: 1
    responses:
      200:
        description: The outcome
        content:
          application/json:
            schema:
              type: object
              properties:
                deleted:
                  type: array
                  items:
                    type: integer
                notDeleted:
                  type: array
                  items:
                    type: integer
      400:
        description: No ids, an id below 1, or more than 200

/api/v1/admin/paints/imports/{id}/cancel:
  post:
    summary: Cancel an import and undo it (Admin only)
    description: >
      Stops the batches still on the queue and rolls back what the import already did: paints it created
      are deleted (or marked deleted when a user already saved one), and paints and bottles it changed go back
      to how they were. Failed rows stay failed. Calling it again is harmless.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
          minimum: 1
    responses:
      200:
        description: What was undone
        content:
          application/json:
            schema:
              type: object
              properties:
                importId:
                  type: integer
                rolledBackRows:
                  type: integer
                  description: Rows that had imported and were undone
                alreadyCancelled:
                  type: boolean
      400:
        description: The id is not a positive integer
      404:
        description: No such import

/api/v1/admin/users:
  get:
    summary: Search/list users (Admin only)
    security:
      - entraId: [access_as_user]
    parameters:
      - name: q
        in: query
        description: Search term (username or email)
        schema:
          type: string
      - name: skip
        in: query
        schema:
          type: integer
          default: 0
      - name: take
        in: query
        schema:
          type: integer
          default: 20
    responses:
      200:
        description: List of users
        content:
          application/json:
            schema:
              type: array
              items:
                $ref: '#/components/schemas/UserDto'

/api/v1/admin/users/count:
  get:
    summary: How many users a search finds, so the list can show "Page 1 of N" (Admin only)
    security:
      - entraId: [access_as_user]
    parameters:
      - name: q
        in: query
        description: Same search term as the list (username or email), at most 100 characters
        schema:
          type: string
    responses:
      200:
        description: The number of matching users
        content:
          application/json:
            schema:
              type: object
              properties:
                total:
                  type: integer
      400:
        description: The search term is longer than 100 characters

/api/v1/admin/users/{id}/role:
  patch:
    summary: Assign a role to an existing user (Admin only)
    description: Sets the user's Entra External ID app role via Microsoft Graph — see docs/auth/authentication-strategy.md ("Reconciling Admin creates Users")
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: string
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/AssignRoleRequest'
    responses:
      204:
        description: Role assigned

/api/v1/admin/users/{id}:
  delete:
    summary: Suspend a user (soft delete — Admin only)
    description: Sets Users.IsDeleted = 1 (reversible). From then on the API answers 403 to every request the user makes. The user's recipes and favorites are left untouched, so restoring the account restores everything. See docs/database/schema.md ("Suspending a user").
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: string
    responses:
      204:
        description: User suspended (IsDeleted = 1)

/api/v1/users/me:
  get:
    summary: Your own profile (signed in)
    responses:
      200:
        description: "{ id, username, preferredLocale, avatarUrlSmall, avatarUrlMedium }"

/api/v1/users/me/locale:
  patch:
    summary: Save your language (signed in)
    requestBody:
      description: "{ locale: 'en' | 'es' }"
    responses:
      204:
        description: Saved
      400:
        description: Any other language

/api/v1/admin/brands:
  get:
    summary: All brands, retired ones included (Admin only)
    responses:
      200:
        description: Array of { id, name, slug, logoUrl, isActive }, by name
  post:
    summary: Add a brand (Admin only)
    description: See docs/workflows/admin.md ("Brands and logos").
    security:
      - entraId: [access_as_user]
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/BrandRequest'
    responses:
      201:
        description: Brand added
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/BrandAdminDto'
      400:
        description: Invalid name, slug or logo address
      409:
        description: Another brand has this name or slug (ignoring case)

/api/v1/admin/brands/{id}:
  put:
    summary: Edit a brand (Admin only)
    description: The whole brand. Renaming also updates the search documents of its paints. There is no delete; retire a brand with isActive false.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
          minimum: 1
    requestBody:
      required: true
      content:
        application/json:
          schema:
            $ref: '#/components/schemas/BrandRequest'
    responses:
      200:
        description: Brand saved
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/BrandAdminDto'
      400:
        description: Invalid name, slug, logo address or id
      404:
        description: No such brand
      409:
        description: Another brand has this name or slug

/api/v1/admin/brands/{id}/logo:
  put:
    summary: Upload a brand's logo (Admin only)
    description: One PNG, JPEG or WebP file (100 bytes to 1 MB, at least 32 px a side) as the multipart field `file`. Stored as WebP, fitted in 512 x 512 keeping its shape, in Blob Storage (container brand-logos); it replaces the previous logo and sets logoUrl.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: integer
          minimum: 1
    requestBody:
      required: true
      content:
        multipart/form-data:
          schema:
            type: object
            required: [file]
            properties:
              file:
                type: string
                format: binary
    responses:
      200:
        description: Logo stored
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/BrandAdminDto'
      400:
        description: Not an image, too small or too large
      404:
        description: No such brand
      503:
        description: No storage account is configured

/api/v1/admin/users/{id}/restore:
  post:
    summary: Restore a suspended user (Admin only)
    description: Sets Users.IsDeleted = 0, so the user's next request works again with all their recipes, favorites and Existences. Restoring an account that is not suspended does nothing. An erased account (isErased) cannot be restored. See docs/database/schema.md ("Suspending a user").
    security:
      - entraId: [access_as_user]
    parameters:
      - name: id
        in: path
        required: true
        schema:
          type: string
    responses:
      204:
        description: User restored (or was not suspended)
      404:
        description: No such user
      409:
        description: The account was erased by its owner and cannot be restored

/api/v1/admin/actions:
  get:
    summary: Who changed what as an Admin, newest first (Admin only)
    description: Every Admin request that is not a read, kept for a year. See docs/workflows/admin.md ("Who changed what").
    security:
      - entraId: [access_as_user]
    parameters:
      - name: skip
        in: query
        schema:
          type: integer
          default: 0
      - name: take
        in: query
        description: 1 to 100
        schema:
          type: integer
          default: 20
    responses:
      200:
        description: "{ items: [{ id, occurredAt, userId, username, action, path, statusCode }], total }"
      400:
        description: skip or take out of range

/api/v1/users/me/inventory:
  get:
    summary: List the caller's Existences (owned paints), most recently added first unless sorted, paginated and filtered like Explore
    description: Each item carries what an Existences row shows — swatch hex, name, brand, brand code, category, finish, color family — plus isFavorite for the heart. A paint removed from the catalog drops out; a discontinued one stays. The filters are the Explore ones, applied to the caller's own paints; `favorite` limits it to favorites (true) or non-favorites (false). Not cached. See docs/database/schema.md ("Existences") and docs/workflows/scan-to-existences.md.
    security:
      - entraId: [access_as_user]
    parameters:
      - $ref: '#/components/parameters/PaintTextFilter'
      - $ref: '#/components/parameters/BrandIdFilter'
      - $ref: '#/components/parameters/PaintCategoryFilter'
      - $ref: '#/components/parameters/PaintFinishFilter'
      - $ref: '#/components/parameters/PaintColorFamilyFilter'
      - $ref: '#/components/parameters/PaintDiscontinuedFilter'
      - name: favorite
        in: query
        description: true = only favorites, false = only the paints that are not favorites.
        schema:
          type: boolean
      - $ref: '#/components/parameters/PaintSort'
      - name: skip
        in: query
        schema:
          type: integer
          default: 0
      - name: take
        in: query
        schema:
          type: integer
          default: 50
    responses:
      200:
        description: Paginated Existences
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaginatedInventoryResponse'

/api/v1/users/me/inventory/{paintId}:
  put:
    summary: Add a paint to the caller's Existences
    description: >
      Idempotent. Without `quantity`, a new paint is added as one pot and one already owned is left alone (its count is kept).
      With `quantity`, the count is set (sp_AddToInventory).
    security:
      - entraId: [access_as_user]
    parameters:
      - name: paintId
        in: path
        required: true
        schema:
          type: integer
      - name: quantity
        in: query
        description: How many pots of this paint the caller owns
        schema:
          type: integer
          minimum: 1
          maximum: 999
    responses:
      204:
        description: Paint is in Existences
      400:
        description: Quantity outside 1 to 999
      404:
        description: Paint doesn't exist or was removed from the catalog
      409:
        description: The caller already owns the maximum of 5,000 paints
  delete:
    summary: Remove a paint from the caller's Existences
    description: Idempotent hard delete (sp_RemoveFromInventory) — a list entry, not content. Doesn't touch favorites.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: paintId
        in: path
        required: true
        schema:
          type: integer
    responses:
      204:
        description: Paint is not in Existences

/api/v1/users/me/inventory/{paintId}/adjust:
  post:
    summary: Add pots of a paint, or take them away
    description: "?delta= from -100 to 100, never 0. Counted in the database, so fast scans never lose one. At zero pots the paint leaves Existences; -1 undoes a scan."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ quantity }, the pots owned now"
      404:
        description: The paint does not exist
      409:
        description: The caller already owns the maximum of 5,000 paints

/api/v1/users/me/inventory/{paintId}/low:
  put:
    summary: Mark a paint you own as running low, or not, with ?isLow=
    description: Marking it also puts it on the shopping list. Unmarking leaves the list alone.
    security:
      - entraId: [access_as_user]
    responses:
      204:
        description: Saved
      404:
        description: The paint is not in Existences

/api/v1/users/me/shopping-list:
  get:
    summary: The caller's shopping list, by brand and code
    description: "?skip= and ?take= (default 50, at most 100). See docs/workflows/shopping-list.md."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ items: [{ paintId, name, nameEs, brand, brandCode, category, finish, hexCode, isDiscontinued, quantity, addedAt, potsOwned, isLow }], total }"

/api/v1/users/me/shopping-list/{paintId}:
  put:
    summary: Add a paint to the shopping list, or set how many pots to buy with ?quantity= (1 to 999)
    description: Adding it again without a quantity keeps the count.
    security:
      - entraId: [access_as_user]
    responses:
      204:
        description: The paint is on the list
      404:
        description: The paint does not exist
      409:
        description: The list already has the maximum of 500 paints
  delete:
    summary: Take a paint off the shopping list (one that is not there is fine)
    security:
      - entraId: [access_as_user]
    responses:
      204:
        description: The paint is not on the list

/api/v1/users/me/shopping-list/{paintId}/bought:
  post:
    summary: Take the paint off the list and add its pots to Existences, both or neither
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ potsOwned }"
      404:
        description: The paint is not on the list
      409:
        description: The caller already owns the maximum of 5,000 paints

/api/v1/users/me/shopping-list/from-recipes:
  post:
    summary: Add the paints your recipes need and you do not own
    description: One recipe with ?recipeId=, or all of them without it.
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ added, limitReached }"
      404:
        description: The recipe is not the caller's

/api/v1/projects:
  get:
    summary: The caller's painting projects, newest first
    description: "?skip= and ?take= (default 20, at most 100). See docs/workflows/projects.md."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ items: [{ id, name, notes, createdAt, updatedAt, stepCount, doneCount, swatches, coverPhotoId }], total }"
  post:
    summary: Create a project
    description: "Body { name, notes, steps: [{ stage, paintIds, recipeId, note, isDone }] }, at most 50 steps, kept in the order sent. A step has up to 6 different paints, in order, or a recipe."
    security:
      - entraId: [access_as_user]
    responses:
      201:
        description: The project, as GET /api/v1/projects/{id}
      400:
        description: A value is wrong, or a step names a paint or recipe that does not exist
      409:
        description: The caller already has the maximum of 100 projects

/api/v1/projects/{id}:
  get:
    summary: One of the caller's projects with its steps
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: "{ id, name, notes, createdAt, updatedAt, steps: [{ stage, note, isDone, paints: [{ paintId, name, nameEs, brand, brandCode, hexCode, inExistences }], recipeId, recipeName }], photos: [{ id, width, height, createdAt, colors: [{ x, y, hexCode, paint: a step's paint or null }] }] }"
      404:
        description: Not the caller's, or deleted
  put:
    summary: Replace the project's name, notes and steps, including which are done
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: The project
      404:
        description: Not the caller's, or deleted
  delete:
    summary: Delete the project and its photos
    security:
      - entraId: [access_as_user]
    responses:
      204:
        description: Deleted
      404:
        description: Not the caller's, or already deleted

/api/v1/projects/{id}/photos:
  post:
    summary: Add a photo to the project
    description: "multipart/form-data with one `file`: JPEG, PNG or WebP, 1 KB to 8 MB, each side at least 64 pixels, 25 megapixels in all. Stored as WebP in two sizes, without what the phone wrote in the file. See docs/workflows/projects.md."
    security:
      - entraId: [access_as_user]
    responses:
      201:
        description: The project, as GET /api/v1/projects/{id}
      400:
        description: Not a usable photo
      404:
        description: Not the caller's project, or deleted
      409:
        description: The project already has 6 photos
      429:
        description: More than 12 a minute
      503:
        description: No storage account is configured

/api/v1/projects/{id}/photos/{photoId}/{size}:
  get:
    summary: One of the project's photos, sm (480 pixels on its longest side) or lg (1600)
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: image/webp, with Cache-Control private, no-store
      404:
        description: Not the caller's, or deleted

/api/v1/projects/{id}/photos/{photoId}:
  delete:
    summary: Delete a photo and the colors picked on it
    security:
      - entraId: [access_as_user]
    responses:
      204:
        description: Deleted
      404:
        description: Not the caller's, or already deleted

/api/v1/projects/{id}/photos/{photoId}/colors:
  put:
    summary: Replace the colors picked on a photo
    description: "Body { colors: [{ x, y, hexCode, paintId }] }, at most 12, kept in the order sent. x and y are parts of the width and the height, 0 to 1; paintId may be left out."
    security:
      - entraId: [access_as_user]
    responses:
      200:
        description: The project
      400:
        description: A value is wrong, or a color names a paint that does not exist
      404:
        description: Not the caller's, or deleted

/api/v1/users/me/favorite-paints:
  get:
    summary: List the caller's favorite paints, most recently saved first unless sorted, paginated and filtered like Explore
    description: Favorites hold paints, not recipes (pendings #49). Joins UserFavorites against vw_ActivePaints — a paint an Admin removes from the catalog silently drops out; a discontinued paint stays, with isDiscontinued = true. The filters are the Explore ones, applied to the caller's favorites; `owned` limits it to paints in their Existences (true) or not (false). Each item says `isFavorite: true` and whether it is also in their Existences (`inExistences`), so a row can show the package button as it stands. Not cached. See docs/database/schema.md ("Favorite paints") and docs/workflows/favorites.md.
    security:
      - entraId: [access_as_user]
    parameters:
      - $ref: '#/components/parameters/PaintTextFilter'
      - $ref: '#/components/parameters/BrandIdFilter'
      - $ref: '#/components/parameters/PaintCategoryFilter'
      - $ref: '#/components/parameters/PaintFinishFilter'
      - $ref: '#/components/parameters/PaintColorFamilyFilter'
      - $ref: '#/components/parameters/PaintDiscontinuedFilter'
      - name: owned
        in: query
        description: true = only paints in my Existences, false = only the ones that are not.
        schema:
          type: boolean
      - $ref: '#/components/parameters/PaintSort'
      - name: skip
        in: query
        schema:
          type: integer
          default: 0
      - name: take
        in: query
        schema:
          type: integer
          default: 20
    responses:
      200:
        description: Paginated favorite paints
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaginatedPaintsResponse'

/api/v1/users/me/favorite-paints/{paintId}:
  put:
    summary: Add a paint to the caller's favorites
    description: Idempotent — favoriting a paint that's already a favorite is a no-op, not an error (sp_AddFavoritePaint).
    security:
      - entraId: [access_as_user]
    parameters:
      - name: paintId
        in: path
        required: true
        schema:
          type: integer
    responses:
      204:
        description: Paint is a favorite
      404:
        description: Paint doesn't exist or was removed from the catalog
  delete:
    summary: Remove a paint from the caller's favorites
    description: Idempotent hard delete of the UserFavorites row (sp_RemoveFavoritePaint) — a preference toggle, not content, so not soft-deleted.
    security:
      - entraId: [access_as_user]
    parameters:
      - name: paintId
        in: path
        required: true
        schema:
          type: integer
    responses:
      204:
        description: Paint is not a favorite

/api/v1/users/me:
  delete:
    summary: Erase own account (GDPR right-to-erasure — self-service, any authenticated role)
    description: Anonymizes Email/Username and sets IsDeleted = 1 on the user row, deletes for good the user's recipes, projects, favorites, Existences and shopping list, in one transaction (sp_EraseUser). See docs/auth/authentication-strategy.md ("GDPR erasure"). Also triggers Entra External ID account deletion via Microsoft Graph.
    security:
      - entraId: [access_as_user]
    responses:
      204:
        description: Account erased

/version:
  get:
    summary: Running build version (anonymous, unversioned path, not under /api/v1)
    description: Returns the build version stamped by the CD pipeline, the short git commit, the environment and the build time. Used by the pipeline's post-deploy version check and by support. See docs/devops/versioning.md.
    security: []
    responses:
      200:
        description: Build info
        content:
          application/json:
            schema:
              type: object
              properties:
                version: { type: string, example: "0.1.42" }
                commit: { type: string, example: "a1b2c3d" }
                environment: { type: string, example: "Production" }
                builtAt: { type: string, format: date-time }

/api/v1/feature-flags:
  get:
    summary: Evaluated feature flags for the current request
    description: No Azure App Configuration access from the browser — this returns already-evaluated booleans. See docs/architecture/feature-flags.md and colorly-web/docs/feature-flags-consumption.md.
    responses:
      200:
        description: Flag name → evaluated boolean. Anonymous; every known flag is present, and one not set in configuration is false.
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/FeatureFlagsDto'

components:
  securitySchemes:
    entraId:
      type: oauth2
      description: Microsoft Entra External ID bearer token with the access_as_user scope. Admin operations also need the Admin app role claim (401 without a token, 403 without the role). See docs/auth/authentication-strategy.md
      flows:
        authorizationCode:
          authorizationUrl: https://{subdomain}.ciamlogin.com/{tenantId}/oauth2/v2.0/authorize
          tokenUrl: https://{subdomain}.ciamlogin.com/{tenantId}/oauth2/v2.0/token
          scopes:
            access_as_user: Call the API as the signed-in user
  parameters:
    PaintTextFilter:
      name: q
      in: query
      description: >
        Words to look for in a paint's name (English or Spanish), brand, brand code or the code printed on a bottle, case ignored.
        Typos in names are tolerated ("Leadbelchr" finds Leadbelcher) and every word has to match. "70.951", "70951" and "70 951" all find the same code, which tolerates no typos.
        With the default sort the best match comes first. Without the search engine, or when it finds nothing, a plain "part of the name or code" match is used instead,
        so "belcher" finds Leadbelcher. Wildcard characters are taken literally. Up to 64 characters; blank is no filter. See docs/architecture/search-strategy.md.
      schema:
        type: string
        maxLength: 64
    BrandIdFilter:
      name: brandId
      in: query
      description: Only this brand (Brands.Id).
      schema:
        type: integer
        minimum: 1
    PaintCategoryFilter:
      name: category
      in: query
      description: Only this category of the brand (Paints.Category, such as Model Color or Base). Exact match, case ignored; combine with brandId, since two brands can use the same name. Up to 64 characters; blank is no filter.
      schema:
        type: string
        maxLength: 64
    PaintFinishFilter:
      name: finish
      in: query
      description: Only this finish (Matt, Gloss, Metallic, ...). Exact match, case ignored. Up to 64 characters; blank is no filter.
      schema:
        type: string
        maxLength: 64
    PaintColorFamilyFilter:
      name: colorFamily
      in: query
      description: Only this color family, a guide worked out from the paint's color (docs/database/schema.md, "Color family"). `None` is the paints with no color (a varnish, a medium, a thinner), which belong to no family. Case ignored; blank is no filter.
      schema:
        type: string
        enum: [Red, Orange, Yellow, Green, Blue, Purple, Pink, Brown, White, Grey, Black, None]
    PaintDiscontinuedFilter:
      name: discontinued
      in: query
      description: true = only discontinued paints, false = only paints still sold; leave it out for both.
      schema:
        type: boolean
    PaintSort:
      name: sort
      in: query
      description: >-
        default = the list's own order (catalog: brand, the brand's order, code, name; Existences: newest added; Favorites: newest saved),
        name, code (brand code), color (rainbow: red, orange, yellow, green, blue, purple, pink, brown, white, grey, black; light to dark inside each),
        newest (the paint added to the catalog last first; in Favorites and Existences the same as default),
        brand (brand name, then the brand's order) or barcode (the first bottle's barcode; paints with none last).
        Add `reverse=true` (catalog list only) to turn any of these round; the Admin Paints table uses it for its column headers.
      schema:
        type: string
        enum: [default, name, code, color, newest, barcode, brand]
        default: default
  schemas:
    CatalogImportDto:
      type: object
      properties:
        id:
          type: integer
        fileName:
          type: string
        createdAt:
          type: string
          format: date-time
          description: When the file was uploaded (UTC)
        uploadedByEmail:
          type: string
          nullable: true
          description: The Admin who uploaded it. null when the account was erased or the upload has no known user.
        status:
          type: string
          enum: [Processing, Completed, Cancelling, Cancelled]
        totalRows:
          type: integer
        succeeded:
          type: integer
        failed:
          type: integer
        cancelledRows:
          type: integer
          description: Rows undone, or skipped, because the import was cancelled
        errors:
          type: array
          items:
            type: object
            properties:
              rowNumber:
                type: integer
                description: Line in the CSV file; the header is line 1
              brandName:
                type: string
                nullable: true
              paintName:
                type: string
                nullable: true
              error:
                type: string

    PaintDto:
      type: object
      properties:
        id:
          type: integer
        brandCode:
          type: string
          nullable: true
          description: The manufacturer's own product code printed on the pot (Paints.BrandCode, formerly SKU) — shown next to brand and name
        brand:
          type: string
          description: Denormalized Brands.Name at read time (Paints.BrandId is the real FK — see docs/database/schema.md). Kept as a flat string here, same as before Brands was introduced, so this is not a breaking change to the read shape.
        name:
          type: string
          description: The English name
        nameEs:
          type: string
          nullable: true
          description: The Spanish name, when the brand gives one. Show it in the Spanish locale and fall back to name when null.
        category:
          type: string
          nullable: true
          description: The brand's range, such as Model Color, Game Color, Inks or Base. Not the finish.
        finish:
          type: string
        colorFamily:
          type: string
          nullable: true
          enum: [Red, Orange, Yellow, Green, Blue, Purple, Pink, Brown, White, Grey, Black]
          description: The family a painter would call its color, worked out from the LAB color (Paints.ColorFamily). A guide; a paint near a border can land on either side.
        hexCode:
          type: string
          nullable: true
          description: '#RRGGBB. Null for a paint with no color (a varnish, a medium): it has no hex, RGB or color family, and no equivalents'
        rgbR:
          type: integer
          nullable: true
        rgbG:
          type: integer
          nullable: true
        rgbB:
          type: integer
          nullable: true
        isDiscontinued:
          type: boolean

    PaintPackageDto:
      type: object
      description: One bottle of a paint — see docs/database/schema.md ("Paint packages")
      properties:
        id:
          type: integer
        volumeMl:
          type: number
          nullable: true
          description: Millilitres; null when not known
        packageCode:
          type: string
          nullable: true
          description: The code printed on this bottle when it differs from the paint's brandCode (the 60 ml primer 73.602 of paint 70.602)
        barcode:
          type: string
          nullable: true
          description: Retail barcode, normalized to EAN-13 (or EAN-8); unique across all bottles
        barcodeDerived:
          type: boolean
          description: The catalog import worked the barcode out from the brand's code instead of reading it from a bottle, so it may be wrong

    PaintWithPackagesDto:
      allOf:
        - $ref: '#/components/schemas/PaintDto'
        - type: object
          properties:
            packages:
              type: array
              description: The bottles the paint is sold in, smallest first (unknown size first). Lists carry none.
              items:
                $ref: '#/components/schemas/PaintPackageDto'

    PaintDetailDto:
      allOf:
        - $ref: '#/components/schemas/PaintWithPackagesDto'
        - type: object
          properties:
            topEquivalencies:
              type: array
              maxItems: 3
              description: The 3 closest paints from other brands, nearest first
              items:
                $ref: '#/components/schemas/PaintMatchDto'

    BrandDto:
      type: object
      properties:
        id:
          type: integer
        name:
          type: string
        slug:
          type: string
        logoUrl:
          type: string
          nullable: true

    BrandAdminDto:
      type: object
      description: A brand as an Admin edits it; retired brands (isActive false) included.
      properties:
        id:
          type: integer
        name:
          type: string
        slug:
          type: string
        logoUrl:
          type: string
          nullable: true
        isActive:
          type: boolean

    BrandRequest:
      type: object
      required: [name]
      properties:
        name:
          type: string
          maxLength: 64
        slug:
          type: string
          maxLength: 64
          pattern: '^[a-z0-9]+(-[a-z0-9]+)*$'
          description: Left out or blank, it is made from the name ("Green Stuff World" → green-stuff-world)
        logoUrl:
          type: string
          maxLength: 256
          nullable: true
          description: An https address of a logo hosted elsewhere; an uploaded logo sets it too. null for none
        isActive:
          type: boolean
          description: Edit only (required there). false retires the brand from the pickers; its paints stay

    PaintMatchDto:
      type: object
      properties:
        paintId:
          type: integer
        brand:
          type: string
        category:
          type: string
          nullable: true
        name:
          type: string
        hexCode:
          type: string
        isDiscontinued:
          type: boolean
        deltaE:
          type: number
          description: Perceptual distance (ΔE2000), 0 is identical
        confidence:
          type: integer
          description: 100 - deltaE x 10, never below 0
        matchQuality:
          type: string
          enum: [Imperceptible, ExcellentMatch, GoodMatch, PoorMatch]
        isFavorite:
          type: boolean
          nullable: true
          description: Null when the caller is not signed in, and when converting a recipe
        inExistences:
          type: boolean
          nullable: true
          description: The caller owns it. Null in the same cases

    RecipeDto:
      type: object
      properties:
        id:
          type: integer
        name:
          type: string
        description:
          type: string
        createdAt:
          type: string
          format: date-time
        updatedAt:
          type: string
          format: date-time
          nullable: true
        ingredients:
          type: array
          description: The ingredients whose paint still exists; a paint an Admin deleted is left out
          items:
            $ref: '#/components/schemas/RecipeIngredientDto'
        missingIngredients:
          type: integer
          description: How many ingredients are left out because their paint was deleted. Saving the recipe clears it.
        predictedHex:
          type: string
          nullable: true
          description: The color the mix should give, an estimate. Null when a paint is missing or none has a color.

    RecipeIngredientDto:
      type: object
      properties:
        paintId:
          type: integer
        paint:
          $ref: '#/components/schemas/PaintDto'
        ratio:
          type: number
          description: Proportion (e.g., 0.5 = 50%)
        order:
          type: integer
        inExistences:
          type: boolean
          description: The caller owns this paint

    RecipeIngredientRequestDto:
      type: object
      required: [paintId, ratio, order]
      properties:
        paintId:
          type: integer
        ratio:
          type: number
        order:
          type: integer

    CreateRecipeRequest:
      type: object
      required: [name, ingredients]
      properties:
        name:
          type: string
          maxLength: 128
          description: Matches PaintRecipes.Name NVARCHAR(128)
        description:
          type: string
          maxLength: 1024
          description: Matches PaintRecipes.Description NVARCHAR(1024)
        ingredients:
          type: array
          minItems: 1
          items:
            $ref: '#/components/schemas/RecipeIngredientRequestDto'

    UpdateRecipeRequest:
      type: object
      description: Same shape as CreateRecipeRequest — an owner edits name, description and ingredients in one call.
      required: [name, ingredients]
      properties:
        name:
          type: string
          maxLength: 128
          description: Matches PaintRecipes.Name NVARCHAR(128)
        description:
          type: string
          maxLength: 1024
          description: Matches PaintRecipes.Description NVARCHAR(1024)
        ingredients:
          type: array
          minItems: 1
          items:
            $ref: '#/components/schemas/RecipeIngredientRequestDto'

    ConvertedRecipeDto:
      type: object
      properties:
        recipeId:
          type: integer
        originalRecipeName:
          type: string
        targetBrandId:
          type: integer
        targetBrand:
          type: string
        isComplete:
          type: boolean
          description: Every ingredient has an equivalent. False when the target brand has no paints; saving such a conversion would drop ingredients and break the 1.0 ratio total, so the client should not offer it
        hasPoorMatch:
          type: boolean
          description: At least one equivalent is a PoorMatch (ΔE above 5). The client should flag it before the user saves
        ingredients:
          type: array
          description: In the recipe's order, with its ratios unchanged
          items:
            type: object
            properties:
              order:
                type: integer
              ratio:
                type: number
              originalPaint:
                $ref: '#/components/schemas/PaintDto'
              equivalentPaint:
                allOf:
                  - $ref: '#/components/schemas/PaintMatchDto'
                nullable: true
              confidence:
                type: integer
                nullable: true
                description: The equivalent's confidence, 0 to 100 (same as equivalentPaint.confidence); null when there is none

    RecipeSummaryDto:
      type: object
      description: A row in the caller's own recipe list — a card's worth of the ingredients (fetch GET /api/v1/recipes/{id} for the paints themselves)
      properties:
        id:
          type: integer
        name:
          type: string
        description:
          type: string
          nullable: true
        createdAt:
          type: string
          format: date-time
        updatedAt:
          type: string
          format: date-time
          nullable: true
        ingredientCount:
          type: integer
          description: Ingredients whose paint still exists
        missingIngredients:
          type: integer
          description: Ingredients left out because their paint was deleted
        swatches:
          type: array
          description: The ingredients' hex codes in recipe order
          items:
            type: string

    PaginatedRecipeResponse:
      type: object
      properties:
        items:
          type: array
          items:
            $ref: '#/components/schemas/RecipeSummaryDto'
        total:
          type: integer

    PaintListItemDto:
      allOf:
        - $ref: '#/components/schemas/PaintDto'
        - type: object
          properties:
            isFavorite:
              type: boolean
              nullable: true
              description: The caller favorited it. null when the caller is not signed in.
            inExistences:
              type: boolean
              nullable: true
              description: In the caller's Existences. null when the caller is not signed in.
            createdAt:
              type: string
              format: date-time
              nullable: true
              description: When the paint was added to the catalog (UTC). Only GET /paints fills it; null in Favorites.

    PaintListPageResponse:
      type: object
      description: Used by GET /api/v1/paints
      properties:
        items:
          type: array
          items:
            $ref: '#/components/schemas/PaintListItemDto'
        total:
          type: integer
          description: How many paints pass the filters, not just this page

    ExploreBrandDto:
      type: object
      properties:
        id:
          type: integer
        name:
          type: string
        slug:
          type: string
        logoUrl:
          type: string
          nullable: true
        paintCount:
          type: integer
          description: Active paints of the brand, with or without a category
        categoryCount:
          type: integer

    ExploreCategoryDto:
      type: object
      properties:
        name:
          type: string
          description: The brand's range, such as Model Color
        paintCount:
          type: integer
        sampleHexCodes:
          type: array
          maxItems: 5
          description: Colors to paint the tile with, in the brand's own order
          items:
            type: string

    ExploreBrandPageDto:
      type: object
      properties:
        brand:
          $ref: '#/components/schemas/ExploreBrandDto'
        categories:
          type: array
          items:
            $ref: '#/components/schemas/ExploreCategoryDto'

    PaginatedPaintsResponse:
      type: object
      description: Used by GET /api/v1/users/me/favorite-paints
      properties:
        items:
          type: array
          items:
            $ref: '#/components/schemas/PaintDto'
        total:
          type: integer

    PaintScanResultDto:
      allOf:
        - $ref: '#/components/schemas/PaintDto'
        - type: object
          properties:
            isInInventory:
              type: boolean
              description: Whether the caller already owns this paint; always false for anonymous calls
            quantity:
              type: integer
              description: How many pots of it the caller owns; 0 when none or anonymous. The scanner offers "add another pot" from it.
            matchedVolumeMl:
              type: number
              nullable: true
              description: The size of the bottle that was scanned, or whose printed code matched. Null when not known, or when the paint's own brand code matched.
            matchedPackageCode:
              type: string
              nullable: true
              description: The code printed on that bottle when it differs from the paint's brandCode

    PaintIdentifyResponse:
      type: object
      properties:
        recognizedText:
          type: array
          items:
            type: string
          description: The text lines OCR found, shown when nothing matched so the user can see what was read
        candidates:
          type: array
          maxItems: 10
          items:
            $ref: '#/components/schemas/PaintScanResultDto'

    InventoryItemDto:
      type: object
      description: One row of the Existences list
      properties:
        paintId:
          type: integer
        name:
          type: string
        brand:
          type: string
        brandCode:
          type: string
          nullable: true
        category:
          type: string
          nullable: true
        finish:
          type: string
          nullable: true
        colorFamily:
          type: string
          nullable: true
        hexCode:
          type: string
        isDiscontinued:
          type: boolean
        isFavorite:
          type: boolean
        addedAt:
          type: string
          format: date-time
        quantity:
          type: integer
          description: How many pots of this paint the user owns (1 to 999)
        isLow:
          type: boolean
          description: The user marked it as running low

    PaginatedInventoryResponse:
      type: object
      properties:
        items:
          type: array
          items:
            $ref: '#/components/schemas/InventoryItemDto'
        total:
          type: integer

    CreatePaintRequest:
      type: object
      required: [brandId, name]
      properties:
        brandCode:
          type: string
          maxLength: 32
          description: The manufacturer's product code; unique per brand (after normalization)
        packages:
          type: array
          maxItems: 10
          description: The bottles, as a whole set (an edit replaces them; leaving it out removes them). Most paints have one or none; primers and auxiliary products have one per size. No two share a size or a barcode.
          items:
            type: object
            properties:
              volumeMl:
                type: number
                nullable: true
                minimum: 0.1
                maximum: 5000
                description: Millilitres, at most one decimal
              packageCode:
                type: string
                maxLength: 32
                nullable: true
                description: The code printed on this bottle when it differs from brandCode
              barcode:
                type: string
                maxLength: 14
                nullable: true
                description: EAN-13, EAN-8, UPC-A or UPC-E; the API validates the check digit and stores it normalized. Unique across all bottles of all paints. The Admin paint form can fill it with the phone scanner
        brandId:
          type: integer
          description: A Brands.Id from GET /api/v1/brands — replaces the previous free-text brand string now that Brands is a normalized table. This is an Admin-only, not-yet-shipped endpoint, so the field is corrected in place rather than versioned; see docs/database/schema.md ("Why a Brands table").
        name:
          type: string
        category:
          type: string
          maxLength: 64
          nullable: true
          description: The brand's range (Paints.Category). Optional; blank is stored as none, and on edit leaving it out clears it. Without a brand code, a paint is unique by brand, category and name.
        nameEs:
          type: string
          maxLength: 64
          nullable: true
          description: The Spanish name. On edit, leaving it out clears it.
        finish:
          type: string
        rgbR:
          type: integer
          nullable: true
        rgbG:
          type: integer
          nullable: true
        rgbB:
          type: integer
          nullable: true
          description: The color is rgbR, rgbG and rgbB together, or hexCode, or both if they agree. Leave all of them out for a paint with no color (a varnish, a medium); an edit that leaves them out clears the color.
        hexCode:
          type: string
          nullable: true
          description: '#RRGGBB, any case. The RGB values are worked out from it when they are left out.'
        releasedYear:
          type: integer

    UpdatePaintRequest:
      allOf:
        - $ref: '#/components/schemas/CreatePaintRequest'
        - type: object
          required: [isDiscontinued]
          description: Replaces every field; an omitted optional field is cleared.
          properties:
            isDiscontinued:
              type: boolean

    UserDto:
      type: object
      properties:
        id:
          type: string
        username:
          type: string
        email:
          type: string
          nullable: true
          description: Read-only copy of the Entra External ID email, refreshed at sign-in; null if the token carried no email claim. PII — UserDto is only returned by Admin endpoints. See docs/auth/authentication-strategy.md
        role:
          type: string
          nullable: true
          enum: [Painter, Admin]
          description: Read from Entra through Microsoft Graph (the app does not store it). Null when Graph is not configured or not reachable.
        avatarUrlSmall:
          type: string
          nullable: true
          description: 64x64 WebP variant — derived from Users.AvatarPath + '-sm.webp', not a stored column. Null if the user has never uploaded a photo (frontend falls back to a pi-user placeholder, see mvp-mockup-spec.md's icon mapping).
        avatarUrlMedium:
          type: string
          nullable: true
          description: 256x256 WebP variant — Users.AvatarPath + '-md.webp'
        isDeleted:
          type: boolean
          description: Suspended by an Admin, or erased by its owner (then isErased is true too)
        isErased:
          type: boolean
          description: The owner erased the account (GDPR). An erased account cannot be restored.
        createdAt:
          type: string
          format: date-time

    AssignRoleRequest:
      type: object
      required: [role]
      properties:
        role:
          type: string
          enum: [Painter, Admin]

    FeatureFlagsDto:
      type: object
      description: Keys match the {Domain}.{FlagName} convention in docs/architecture/feature-flags.md — this schema is the source openapi-typescript generates the frontend's FeatureFlagName union from, see colorly-web/docs/feature-flags-consumption.md
      properties:
        RecipeConversion.Enabled:
          type: boolean
        RecipeConversion.AsyncViaQueue:
          type: boolean
        Search.NewMatchAlgorithm:
          type: boolean
```
