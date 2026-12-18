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

Every `skip`/`take` pair below is a thin passthrough to database-level (or Meilisearch-level, for `/api/v1/paints`) paging — the API layer never fetches a full result set and slices it in memory. See ["Pagination" in schema.md](../database/schema.md#pagination-implemented-at-the-database-level-the-api-is-a-thin-passthrough) for why this is implemented as `OFFSET`/`FETCH` against an already-matching index rather than app-level slicing or cursor-based pagination.

## Timestamps

Every `format: date-time` field below (`createdAt`, `deletedAt`, `savedAt`, etc.) is a **UTC ISO-8601 string** (`2026-01-15T14:30:00Z`) — the database only ever stores and returns UTC, never a localized or server-local time; see [schema.md](../database/schema.md#timestamps-always-utc-never-local-server-time). Converting to the viewer's local time for display is entirely a frontend concern.

## Key Endpoints

```yaml
/api/v1/paints:
  get:
    summary: Search paints by brand or name
    description: Today this reads SQL Server with skip/take (take 1-100) and the brand filter. The text search `q` arrives with Meilisearch and is ignored until then.
    parameters:
      - name: q
        in: query
        description: Search term (brand or paint name)
        schema:
          type: string
      - name: brand
        in: query
        description: Filter by brand name (Citadel, Vallejo, etc — matches Brands.Name; see docs/database/schema.md). Kept as a name, not brandId, since this is a Meilisearch filter value, not a foreign key lookup — see docs/architecture/search-strategy.md.
        schema:
          type: string
      - name: category
        in: query
        description: Filter by the brand's range (Paints.Category, such as Model Color or Base). Exact match, case ignored; combines with brand; a blank value is no filter. Up to 64 characters.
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
        description: Paginated paints
        content:
          application/json:
            schema:
              $ref: '#/components/schemas/PaginatedPaintsResponse'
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
              $ref: '#/components/schemas/PaintDto'
      400:
        description: Invalid field, unknown brand, or unreadable body
      409:
        description: The brand code, barcode, or (without a brand code) name in the same category is already taken

/api/v1/paints/{id}:
  get:
    summary: Get a single paint's detail, including its top 3 brand equivalencies
    description: Backs screen 1's paint detail Sidebar/Dialog in docs/frontend/mvp-mockup-spec.md. Equivalents are worked out when the detail is requested — see docs/workflows/paint-browse-and-detail.md.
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
              $ref: '#/components/schemas/PaintDto'
      400:
        description: Invalid field, unknown brand, or unreadable body
      404:
        description: Paint doesn't exist or was removed
      409:
        description: The brand code, barcode, or (without a brand code) name is already taken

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

/api/v1/paints/lookup:
  get:
    summary: Find a paint by barcode, or paints by brand code (Existences scanner and manual entry)
    description: 'Exactly one mode per call — barcode, or brandId + code. Anonymous calls work (catalog data only); with a token, each result also says whether it''s already in the caller''s Existences. An unknown barcode returns 404 and logs an UnknownBarcodeScanned event (the code only). See docs/architecture/existences.md.'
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
    description: Returns the 10 nearest paints, closest first, however far they are. matchQuality is PoorMatch above ΔE 5. See docs/workflows/camera-color-match.md.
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
    description: Reads every row from vw_ActivePaints and re-indexes it. See docs/architecture/search-strategy.md.
    security:
      - entraId: [access_as_user]
    responses:
      202:
        description: Reindex started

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

/api/v1/users/me/inventory:
  get:
    summary: List the caller's Existences (owned paints), most recently added first, paginated
    description: Each item carries what an Existences row shows — swatch hex, name, brand, brand code — plus isFavorite for the heart. A paint removed from the catalog drops out; a discontinued one stays. See docs/database/schema.md ("Existences").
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
    description: Idempotent — adding a paint the caller already owns is a no-op (sp_AddToInventory).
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
        description: Paint is in Existences
      404:
        description: Paint doesn't exist or was removed from the catalog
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

/api/v1/users/me/favorite-paints:
  get:
    summary: List the caller's favorite paints, most recently saved first, paginated
    description: Favorites hold paints, not recipes (pendings #49). Joins UserFavorites against vw_ActivePaints — a paint an Admin removes from the catalog silently drops out; a discontinued paint stays, with isDiscontinued = true. See docs/database/schema.md ("Favorite paints").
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
    description: Anonymizes Email/Username and sets IsDeleted = 1 on the user row, soft-deletes the user's recipes and deletes their favorites and Existences, in one transaction (sp_EraseUser). See docs/auth/authentication-strategy.md ("GDPR erasure"). Also triggers Entra External ID account deletion via Microsoft Graph.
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
    description: No Azure App Configuration access from the browser — this returns already-evaluated booleans. See docs/architecture/feature-flags.md and docs/frontend/feature-flags-consumption.md.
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
        status:
          type: string
          enum: [Processing, Completed]
        totalRows:
          type: integer
        succeeded:
          type: integer
        failed:
          type: integer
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
        barcode:
          type: string
          nullable: true
          description: Retail barcode, normalized to EAN-13 (or EAN-8)
        brand:
          type: string
          description: Denormalized Brands.Name at read time (Paints.BrandId is the real FK — see docs/database/schema.md). Kept as a flat string here, same as before Brands was introduced, so this is not a breaking change to the read shape.
        name:
          type: string
        category:
          type: string
          nullable: true
          description: The brand's range, such as Model Color, Game Color, Inks or Base. Not the finish.
        finish:
          type: string
        hexCode:
          type: string
        rgbR:
          type: integer
        rgbG:
          type: integer
        rgbB:
          type: integer
        isDiscontinued:
          type: boolean

    PaintDetailDto:
      allOf:
        - $ref: '#/components/schemas/PaintDto'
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
          items:
            $ref: '#/components/schemas/RecipeIngredientDto'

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

    PaginatedPaintsResponse:
      type: object
      description: Used by GET /api/v1/paints (search) and GET /api/v1/users/me/favorite-paints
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
        hexCode:
          type: string
        isDiscontinued:
          type: boolean
        isFavorite:
          type: boolean
        addedAt:
          type: string
          format: date-time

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
      required: [brandId, name, rgbR, rgbG, rgbB, hexCode]
      properties:
        brandCode:
          type: string
          maxLength: 32
          description: The manufacturer's product code; unique per brand (after normalization)
        barcode:
          type: string
          maxLength: 14
          description: EAN-13, EAN-8, UPC-A or UPC-E; the API validates the check digit and stores it normalized. Unique across paints. The Admin paint form can fill it with the phone scanner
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
        finish:
          type: string
        rgbR:
          type: integer
        rgbG:
          type: integer
        rgbB:
          type: integer
        hexCode:
          type: string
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
          enum: [Painter, Admin]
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
      description: Keys match the {Domain}.{FlagName} convention in docs/architecture/feature-flags.md — this schema is the source openapi-typescript generates the frontend's FeatureFlagName union from, see docs/frontend/feature-flags-consumption.md
      properties:
        RecipeConversion.Enabled:
          type: boolean
        RecipeConversion.AsyncViaQueue:
          type: boolean
        Search.NewMatchAlgorithm:
          type: boolean
```
