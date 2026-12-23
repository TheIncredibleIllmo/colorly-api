# Data Model

Moved out of the main MVP overview so schema changes don't require touching the executive summary. Once implementation starts, the main DDL block becomes `database/migrations/V1__initial_schema.sql` and each block headed with a file path becomes that file (see [migration-strategy.md](migration-strategy.md)) — for now this doc is the single source of truth.

> **Scope change (pendings #49):** community features are out of the product. There are no comments, no notifications, no public recipes and no recipe favorites. Recipes are private to their owner, and Favorites now holds **paints**. The `PaintComments` and `Notifications` tables, `PaintRecipes.IsPublic`, `Users.IsCommentBanned`, `vw_ActiveComments`, `vw_PublicRecipes` and the comment/notification stored procedures were removed from this doc rather than left in place.

## Entity Relationship Diagram

```mermaid
erDiagram
    USERS ||--o{ CATALOG_IMPORTS : starts
    CATALOG_IMPORTS ||--o{ CATALOG_IMPORT_ROWS : has
    BRANDS ||--o{ PAINTS : "manufactures"
    PAINTS ||--o{ RECIPE_INGREDIENTS : contains
    PAINTS ||--o{ PAINT_EQUIVALENCIES : "source_of"
    PAINTS ||--o{ PAINT_EQUIVALENCIES : "equivalent_to"
    PAINTS ||--o{ USER_FAVORITES : "favorited_by"
    USERS ||--o{ PAINT_RECIPES : creates
    PAINT_RECIPES ||--o{ RECIPE_INGREDIENTS : "has"
    USERS ||--o{ USER_FAVORITES : has
    PAINTS ||--o{ USER_PAINT_INVENTORY : "owned_as"
    PAINTS ||--o{ PAINT_PACKAGES : "sold_in"
    USERS ||--o{ USER_PAINT_INVENTORY : owns

    BRANDS {
        int Id PK
        string Name
        string Slug
        string LogoUrl
        bit IsActive
        datetime CreatedAt
        bit IsDeleted
    }

    PAINT_PACKAGES {
        int Id PK
        int PaintId FK
        decimal VolumeMl "ml, null when unknown"
        string PackageCode "printed on this bottle, if not the paint's"
        string PackageCodeNormalized
        string Barcode "unique when present"
        bit BarcodeDerived "computed by the import"
    }

    PAINTS {
        int Id PK
        int BrandId FK
        string BrandCode
        string BrandCodeNormalized
        string Name
        string Category
        string Finish
        string ColorFamily "computed from LAB"
        int RgbR
        int RgbG
        int RgbB
        decimal LabL
        decimal LabA
        decimal LabB
        string HexCode
        int ReleasedYear
        bit IsDiscontinued
        int Position
        nvarchar CreatedBy FK
        datetime CreatedAt
        nvarchar UpdatedBy FK
        datetime UpdatedAt
        bit IsDeleted
    }

    PAINT_EQUIVALENCIES {
        int Id PK
        int SourcePaintId FK
        int EquivalentPaintId FK
        decimal DeltaE
        string ConversionNotes
        datetime CreatedAt
    }

    USERS {
        nvarchar Id PK
        string Username
        string Email
        string PreferredLocale
        string AvatarPath
        nvarchar CreatedBy FK
        datetime CreatedAt
        nvarchar UpdatedBy FK
        datetime UpdatedAt
        bit IsDeleted
    }

    PAINT_RECIPES {
        int Id PK
        nvarchar UserId FK
        string Name
        string Description
        datetime CreatedAt
        datetime UpdatedAt
        bit IsDeleted
    }

    RECIPE_INGREDIENTS {
        int Id PK
        int RecipeId FK
        int PaintId FK
        decimal Ratio
        int Order
    }

    USER_FAVORITES {
        nvarchar UserId FK
        int PaintId FK
        datetime SavedAt
    }

    USER_PAINT_INVENTORY {
        nvarchar UserId FK
        int PaintId FK
        datetime AddedAt
    }

    CATALOG_IMPORTS {
        int Id PK
        string FileName
        int TotalRows
        nvarchar CreatedBy FK
        datetime CreatedAt
    }

    CATALOG_IMPORT_ROWS {
        int ImportId FK
        int RowNumber
        string BrandName
        string PaintName
        string Error
    }
```

This ERD also appears standalone in [diagrams/entity-relationship.md](../diagrams/entity-relationship.md).

## SQL Schema DDL

Run against SQL Server 2022 with Flyway in Docker on 2026-12-16. SQL Server warns that the composite primary keys of `UserFavorites` and `UserPaintInventory` could exceed 900 bytes with a 450-character user id. An Entra `oid` is 36 characters, so the warning is harmless.

```sql
-- Brands (paint manufacturers) — normalized lookup, replacing what used to be a free-text
-- Paints.Brand NVARCHAR column; see "Why a Brands table" below for the reasoning.
CREATE TABLE [dbo].[Brands] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [Name] NVARCHAR(64) NOT NULL,
    [Slug] NVARCHAR(64) NOT NULL,        -- URL/enum-safe key, e.g. 'green-stuff-world' — replaces the hardcoded targetBrand enum in docs/api/api-contract.md
    [LogoUrl] NVARCHAR(256) NULL,
    [IsActive] BIT NOT NULL DEFAULT 1,   -- hides a retired brand from new-paint/recipe-conversion pickers without breaking FKs on paints that already reference it
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    [IsDeleted] BIT NOT NULL DEFAULT 0,
    CONSTRAINT [UK_BrandName] UNIQUE ([Name]),
    CONSTRAINT [UK_BrandSlug] UNIQUE ([Slug])
);

-- Users (shadow profile table — see note below)
CREATE TABLE [dbo].[Users] (
    [Id] NVARCHAR(450) PRIMARY KEY,          -- Microsoft Entra External ID `oid` claim; kept at 450 (not a power of 2) — SQL Server's 900-byte max index key size caps it here
    [Username] NVARCHAR(32) NOT NULL,
    [Email] NVARCHAR(254) NULL,              -- read-only copy of Entra's value, refreshed at sign-in by sp_UpsertUser; NULL if the token had no email claim. 254 = the practical maximum email length. See "First sign-in" below
    [PreferredLocale] NVARCHAR(8) NOT NULL DEFAULT 'en',  -- 'en' | 'es' — see colorly-web/docs/i18n/localization-strategy.md
    [AvatarPath] NVARCHAR(200) NULL,  -- Blob key prefix, e.g. 'avatars/{Id}/{uploadId}' — '-sm.webp'/'-md.webp' size variants derived by suffix, not separate columns; see docs/architecture/user-avatar-storage.md
    [CreatedBy] NVARCHAR(450) NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    [UpdatedBy] NVARCHAR(450) NULL,
    [UpdatedAt] DATETIME NULL,
    [IsDeleted] BIT NOT NULL DEFAULT 0,      -- account suspension (Admin) or GDPR erasure — see "Soft-delete audit" below
    [ErasedAt] DATETIME NULL,                -- V12: set by sp_EraseUser; an erased account cannot be restored (sp_RestoreUser)
    CONSTRAINT [FK_UserCreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [Users]([Id]),
    CONSTRAINT [FK_UserUpdatedBy] FOREIGN KEY ([UpdatedBy]) REFERENCES [Users]([Id])
    -- No PreferredBrandId here — considered and dropped; see docs/auth/authentication-strategy.md
    -- ("What this app owns about a user vs. what Entra owns") for why, and what replaces it
    -- (a "Manage account" redirect to Entra External ID, not a new local field).
);

-- Paints Table
CREATE TABLE [dbo].[Paints] (
    [Id] INT IDENTITY(1,1) PRIMARY KEY NONCLUSTERED,  -- the table's one clustered index is idx_lab_space, below
    [BrandId] INT NOT NULL,
    [BrandCode] NVARCHAR(32) NULL,       -- the manufacturer's own product code printed on the pot (e.g. a Vallejo-style '70.951'); shown in the UI
    [BrandCodeNormalized] AS CAST(UPPER(REPLACE(REPLACE(REPLACE([BrandCode], ' ', ''), '.', ''), '-', '')) AS NVARCHAR(32)) PERSISTED,  -- what lookups match on
    [Name] NVARCHAR(64) NOT NULL,        -- the English name
    [NameEs] NVARCHAR(64) NULL,          -- the Spanish name when the brand publishes one (V10); the es locale shows it and falls back to Name
    [Category] NVARCHAR(64) NULL,        -- the range the brand sells it in: Vallejo's Model Color, Game Color, Xpress Color, Inks; Citadel's Base, Layer, Shade. Free text per brand. Not the finish
    [Finish] NVARCHAR(64) NULL,
    [RgbR] SMALLINT NULL,                -- the color columns are NULL together for a paint with no color: a varnish, a medium (V10)
    [RgbG] SMALLINT NOT NULL,
    [RgbB] SMALLINT NOT NULL,
    [LabL] DECIMAL(5,2) NULL,
    [LabA] DECIMAL(5,2) NOT NULL,
    [LabB] DECIMAL(5,2) NOT NULL,
    [HexCode] NVARCHAR(8) NULL,
    [ReleasedYear] SMALLINT NULL,
    [IsDiscontinued] BIT DEFAULT 0,
    [Position] INT NULL,
    [CreatedBy] NVARCHAR(450) NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    [UpdatedBy] NVARCHAR(450) NULL,
    [UpdatedAt] DATETIME NULL,
    [IsDeleted] BIT NOT NULL DEFAULT 0,
    CONSTRAINT [FK_PaintBrand] FOREIGN KEY ([BrandId]) REFERENCES [Brands]([Id]),
    CONSTRAINT [FK_PaintCreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [Users]([Id]),
    CONSTRAINT [FK_PaintUpdatedBy] FOREIGN KEY ([UpdatedBy]) REFERENCES [Users]([Id]),
    INDEX [idx_brand_code] ([BrandCodeNormalized], [BrandId]),
    INDEX [idx_brand_name] ([BrandId], [Name]),
    INDEX [idx_rgb] ([RgbR], [RgbG], [RgbB])
    -- No FULLTEXT INDEX: typo-tolerant text search is Meilisearch's job (docs/architecture/search-strategy.md),
    -- and the plain LIKE in fn_FilteredPaints is the fallback when it is off, down or finds nothing.
);

-- Paint Equivalencies (Pre-computed for fast lookup)
CREATE TABLE [dbo].[PaintEquivalencies] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [SourcePaintId] INT NOT NULL,
    [EquivalentPaintId] INT NOT NULL,
    [DeltaE] DECIMAL(5,2) NOT NULL,         -- CIEDE2000 (ΔE2000), computed by dbo.fn_DeltaE2000 — see "Color difference" below
    [ConversionNotes] NVARCHAR(512) NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    CONSTRAINT [UK_SourceEquivalent] UNIQUE ([SourcePaintId], [EquivalentPaintId]),
    CONSTRAINT [FK_SourcePaint] FOREIGN KEY ([SourcePaintId]) REFERENCES [Paints]([Id]),
    CONSTRAINT [FK_EquivalentPaint] FOREIGN KEY ([EquivalentPaintId]) REFERENCES [Paints]([Id]),
    INDEX [idx_source] ([SourcePaintId], [DeltaE])
);

-- User Paint Recipes — always private to their owner (see "Recipe visibility" below)
CREATE TABLE [dbo].[PaintRecipes] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [UserId] NVARCHAR(450) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [Description] NVARCHAR(1024) NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    [UpdatedAt] DATETIME NULL,
    [IsDeleted] BIT NOT NULL DEFAULT 0,  -- Owner-initiated soft delete (DeleteRecipe) or GDPR erasure — see "Soft-delete audit" below
    CONSTRAINT [FK_RecipeUser] FOREIGN KEY ([UserId]) REFERENCES [Users]([Id]) ON DELETE CASCADE,
    INDEX [idx_user_recipes] ([UserId], [CreatedAt] DESC)   -- matches sp_ListUserRecipes' filter + sort exactly
);

-- Recipe Ingredients (many-to-many with ordering)
CREATE TABLE [dbo].[RecipeIngredients] (
    [Id] INT PRIMARY KEY IDENTITY(1,1),
    [RecipeId] INT NOT NULL,
    [PaintId] INT NOT NULL,
    [Ratio] DECIMAL(3,2) NOT NULL,
    [Order] SMALLINT NOT NULL,
    CONSTRAINT [FK_Recipe] FOREIGN KEY ([RecipeId]) REFERENCES [PaintRecipes]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_Paint] FOREIGN KEY ([PaintId]) REFERENCES [Paints]([Id]),
    INDEX [idx_recipe_order] ([RecipeId], [Order])
);

-- User Favorites — favorite PAINTS (not recipes); see "Favorite paints" below
CREATE TABLE [dbo].[UserFavorites] (
    [UserId] NVARCHAR(450) NOT NULL,
    [PaintId] INT NOT NULL,
    [SavedAt] DATETIME DEFAULT GETUTCDATE(),
    PRIMARY KEY ([UserId], [PaintId]),         -- also serves "list my favorites" (leading UserId)
    CONSTRAINT [FK_FavoriteUser] FOREIGN KEY ([UserId]) REFERENCES [Users]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_FavoritePaint] FOREIGN KEY ([PaintId]) REFERENCES [Paints]([Id])
    -- No ON DELETE CASCADE from Paints: paints are only ever soft-deleted, and a soft-deleted
    -- paint drops out of the favorites list through vw_ActivePaints instead.
);

-- Paint packages: the bottles a paint is sold in (size, printed code, barcode) — see "Paint packages" below
CREATE TABLE [dbo].[PaintPackages] (
    [Id] INT IDENTITY(1,1) PRIMARY KEY,
    [PaintId] INT NOT NULL,
    [VolumeMl] DECIMAL(6,1) NULL,        -- millilitres; NULL when not known
    [PackageCode] NVARCHAR(32) NULL,     -- the code printed on this bottle when it differs from Paints.BrandCode
    [PackageCodeNormalized] AS CAST(UPPER(REPLACE(REPLACE(REPLACE([PackageCode], ' ', ''), '.', ''), '-', '')) AS NVARCHAR(32)) PERSISTED,
    [Barcode] NVARCHAR(14) NULL,         -- retail barcode, normalized to EAN-13 (or EAN-8) by the API before it's stored or looked up
    [BarcodeDerived] BIT NOT NULL CONSTRAINT [DF_PaintPackage_BarcodeDerived] DEFAULT 0,  -- 1 = computed by the catalog import, not read from a bottle
    CONSTRAINT [FK_PaintPackagePaint] FOREIGN KEY ([PaintId]) REFERENCES [Paints]([Id]),
    CONSTRAINT [CK_PaintPackage_Volume] CHECK ([VolumeMl] IS NULL OR [VolumeMl] > 0)
);
CREATE UNIQUE INDEX [ux_package_barcode] ON [dbo].[PaintPackages] ([Barcode]) WHERE [Barcode] IS NOT NULL;
CREATE UNIQUE INDEX [ux_package_paint_volume] ON [dbo].[PaintPackages] ([PaintId], [VolumeMl]) WHERE [VolumeMl] IS NOT NULL;
CREATE INDEX [idx_package_code] ON [dbo].[PaintPackages] ([PackageCodeNormalized]) INCLUDE ([PaintId]);

-- Existences: the paints a user owns — see "Existences" below and docs/architecture/existences.md
CREATE TABLE [dbo].[UserPaintInventory] (
    [UserId] NVARCHAR(450) NOT NULL,
    [PaintId] INT NOT NULL,
    [AddedAt] DATETIME DEFAULT GETUTCDATE(),
    [Quantity] INT NOT NULL DEFAULT 1,         -- pots owned, 1 to 999 (V14)
    PRIMARY KEY ([UserId], [PaintId]),         -- one row per owned paint; also serves "list my Existences"
    CONSTRAINT [FK_InventoryUser] FOREIGN KEY ([UserId]) REFERENCES [Users]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_InventoryPaint] FOREIGN KEY ([PaintId]) REFERENCES [Paints]([Id])
);

-- A brand code identifies at most one paint of a brand. Filtered, so paints without one don't collide.
-- (Filtered-index predicates can't reference computed columns, hence BrandCode IS NOT NULL.)
-- Barcodes are not here: a barcode identifies a bottle, see PaintPackages and "Paint packages" below.
CREATE UNIQUE INDEX [ux_paint_brand_code] ON [dbo].[Paints] ([BrandId], [BrandCodeNormalized]) WHERE [BrandCode] IS NOT NULL;

-- Spatial-locality index for ΔE nearest-neighbor lookups — see docs/observability/database-telemetry.md
CREATE CLUSTERED INDEX [idx_lab_space]
ON [dbo].[Paints] ([LabL], [LabA], [LabB]);

-- Least-privilege role for the app's own Managed Identity connection — EXECUTE only,
-- no table grants; see docs/infrastructure/terraform-strategy.md for how the App
-- Service's identity gets added as a member of this role post-deploy.
CREATE ROLE [db_executor];
GRANT EXECUTE ON SCHEMA::[dbo] TO [db_executor];
```

> **Note on `Users`:** since auth moves to Microsoft Entra External ID (see [../auth/authentication-strategy.md](../auth/authentication-strategy.md)), there's no local ASP.NET Identity store (`AspNetUsers`, as the original doc assumed). `Users` here is a thin shadow table keyed by the Entra `oid` claim, holding the app-specific profile fields (`Username`, `PreferredLocale`, `AvatarPath`) plus one read-only identity copy, `Email`, refreshed from the token at sign-in. See [colorly-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/i18n/localization-strategy.md) for how `PreferredLocale` is set and used, and [../auth/authentication-strategy.md](../auth/authentication-strategy.md#what-this-app-owns-about-a-user-vs-what-entra-owns) for the fuller rule this list follows — Entra stays the system of record for email, and name and password are never stored here. A `PreferredBrand` column that used to live here was removed for being unused, and `IsCommentBanned` went with the comments feature. There is deliberately no `Role` column: the `Painter`/`Admin` role is an Entra External ID app role carried as a token claim, not app-owned data — see [../auth/authentication-strategy.md](../auth/authentication-strategy.md).

## First sign-in: `sp_UpsertUser`

Called by the API's `UserProvisioningMiddleware` on every authenticated request (see [authentication-strategy.md](../auth/authentication-strategy.md#first-sign-in-creating-the-users-row)). It creates the row on first sign-in, afterwards only refreshes the `Email` copy, and reports whether the user is blocked (suspended or erased):

```sql
-- database/repeatable/StoredProcedures/R__sp_UpsertUser.sql
CREATE OR ALTER PROCEDURE [dbo].[sp_UpsertUser]
    @UserId NVARCHAR(450),        -- the token's oid claim
    @Email NVARCHAR(254) = NULL,  -- the token's email claim; NULL if absent
    @DisplayName NVARCHAR(256) = NULL -- the token's name claim; used only for a new row
AS
BEGIN
    SET NOCOUNT ON;

    -- Never let an email become the username: some flows put the email in the name claim,
    -- and the username is shown in places (the nav, Admin lists) where the email shouldn't be.
    DECLARE @Username NVARCHAR(32) =
        CASE WHEN NULLIF(LTRIM(RTRIM(@DisplayName)), '') IS NULL OR @DisplayName LIKE '%@%'
             THEN CONCAT('painter-', LEFT(@UserId, 8))
             ELSE LEFT(LTRIM(RTRIM(@DisplayName)), 32) END;

    UPDATE [dbo].[Users]
    SET [Email] = @Email, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId AND [IsDeleted] = 0 -- never write back over an erased account
      AND ([Email] IS NULL OR [Email] <> @Email) AND @Email IS NOT NULL;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[Users] WHERE [Id] = @UserId)
    BEGIN
        BEGIN TRY
            INSERT INTO [dbo].[Users] ([Id], [Username], [Email]) VALUES (@UserId, @Username, @Email);
        END TRY
        BEGIN CATCH
            IF ERROR_NUMBER() <> 2627 THROW; -- a concurrent first request already inserted the row: fine
        END CATCH
    END

    -- Suspended and erased users are blocked: the API rejects their requests.
    SELECT [IsDeleted] AS [IsBlocked] FROM [dbo].[Users] WHERE [Id] = @UserId;
END
```

- Reads `Users`, not `vw_ActiveUsers`, on purpose: it must see suspended rows so it doesn't try to insert a duplicate, and it never touches `IsDeleted`, so a suspended user signing in stays suspended and is rejected.
- An erased user (GDPR) can't sign in again, because erasure also deletes the Entra account. A token issued before the erasure is rejected too, and doesn't write the email back.
- Never passes a C# timestamp, per the UTC rule below.

## Timestamps: always UTC, never local server time

Every `DATETIME` column in this schema — `CreatedAt`, `UpdatedAt`, `SavedAt` — stores UTC, no exceptions. This is already what every default above does (`GETUTCDATE()`, never `GETDATE()`), so this section names an existing, consistent pattern as an explicit rule rather than describing a change:

- **Defaults use `GETUTCDATE()`.** Every `CreatedAt DATETIME DEFAULT GETUTCDATE()` above is UTC at the moment the row is inserted — SQL Server's own clock, not the app server's, and not affected by either machine's local timezone/DST setting.
- **Explicit updates inside a stored procedure also use `GETUTCDATE()`**, never a value passed in from C# — `sp_SuspendUser`'s and `sp_UpsertUser`'s `UpdatedAt = GETUTCDATE()` are the pattern: one clock (the database's own) decides every timestamp it writes, so there's no clock-skew question between an app server and the DB server, and no C# `DateTime`/`DateTimeOffset` value ever needs to cross the wire just to become an audit column.
- **The API layer reflects this back honestly** — every `date-time`-formatted field in [api-contract.md](../api/api-contract.md) (`createdAt`, etc.) is a UTC ISO-8601 string (`2026-01-15T14:30:00Z`), never localized server-side. Converting to the viewer's local time for display is a frontend concern (the browser already knows the viewer's timezone; the backend doesn't need to and shouldn't guess it) — see [localization-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/i18n/localization-strategy.md) for the same "format at the edge, store/transmit neutrally" principle already applied to locale.
- **The one place C# constructs a timestamp itself** (rather than letting `GETUTCDATE()` handle it) is a message payload, not a database row — e.g. the idempotency timestamp on an async message in [messaging.md](../architecture/messaging.md#topology). That value comes from `TimeProvider.GetUtcNow()`, never `DateTime.Now`/`DateTime.UtcNow` directly — see [backend-architecture.md](../architecture/backend-architecture.md#time-inject-timeprovider-never-call-datetimenowdatetimeutcnow-directly) for why, and for why this doesn't extend to the DB-timestamp columns above (they're already correctly DB-generated and `TimeProvider` doesn't need to get involved).

## Why a `Brands` table, not a free-text column

`Paints.Brand` used to be a plain `NVARCHAR` — fine as long as nothing needed a clean, canonical list of brands to pick from. Two things now do: a **brand filter/dropdown when building a recipe's ingredient list** (see [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#5-create-recipe--localerecipesnew-authenticated)) and the **recipe-conversion `targetBrand` selector**, which was a hardcoded YAML enum in [api-contract.md](../api/api-contract.md) — itself already flagged as brittle back when the brand list was first corrected (see [pendings.md](../general/pendings.md), item #23). A free-text column can't back either cleanly: nothing stops `"Citadel"` and `"citadel"` (or a trailing space) from being two different values a `SELECT DISTINCT` would show as separate dropdown entries, and a hardcoded enum needs an API deploy every time a brand is added or renamed. (`Users.PreferredBrand` used to be the same free-text shape too, but it's since been removed entirely rather than normalized — see [authentication-strategy.md](../auth/authentication-strategy.md#what-this-app-owns-about-a-user-vs-what-entra-owns) — so `Brands` is justified by the two reasons above alone.)

`Brands` fixes both: one canonical row per manufacturer, `Slug` gives the recipe-conversion selector and any URL-facing reference a stable, enum-safe key without a hardcoded list in the API layer, and `IsActive` lets a brand be retired from new pickers (stop offering it when creating a paint or converting a recipe) without breaking the FK on paints that already reference it — a different lifecycle than `IsDeleted`, which is the "this row shouldn't exist at all" flag every other table in this schema already uses.

**This is a pre-launch schema correction, not a live migration.** Per [migration-strategy.md](migration-strategy.md), nothing has been scaffolded or deployed yet ("docs-only phase") — so `Paints.Brand` is corrected directly in this doc's DDL, the same way the brand list itself was corrected in place back in pendings #23, rather than writing a `V2__normalize_brands.sql` migration against a schema that has never actually run anywhere. Once this schema is deployed for real, a future change of this shape would need an actual versioned migration (backfill `Brands` from `DISTINCT Brand`, add `BrandId`, drop `Brand`) — that's a "when this project has a real database to migrate" concern, not a "how do we write it correctly today" one. The same applies to the community-feature removal (pendings #49): the tables are simply deleted from this DDL, not dropped by a migration.

**Seeding** (`V4__seed_brands.sql`, below): the five brands the MVP scope now commits to — **Vallejo, AK, Monument, Citadel, Green Stuff World** (corrected again from the earlier four-brand list; see [pendings.md](../general/pendings.md), item #37) — are seeded by a versioned migration, so they exist before the 500+ paints are imported (see [database-seeding.md](../workflows/database-seeding.md)) and every seeded `Paints.BrandId` has somewhere to point.

## Paint category: the brand's range, kept as text on the paint

A brand sells its paints in ranges: Vallejo has Model Color, Game Color, Xpress Color and Inks; Citadel has Base, Layer, Shade and so on. `Paints.Category` holds that name (`NVARCHAR(64)`, optional). It is added by `V7__add_paint_category.sql`.

- **Not the finish.** `Finish` says how the paint dries (matt, metallic). Category says which line it belongs to. A Vallejo Model Color and a Game Color can both be matt.
- **Text, not a table.** Ranges belong to one brand and differ from brand to brand, and nothing yet needs an Admin screen to manage them. The paint form and the CSV carry the name, and a brand's categories come from a `SELECT DISTINCT` over its active paints (`sp_ListBrandCategories`, served by `GET /api/v1/brands/{id}/categories`) for the filter dropdown and the paint form's suggestions. If ranges need their own data (logos, order, retiring one), that is a `PaintCategories` table later, filled from the distinct values.
- **Spelling is the Admin's to keep.** "Model Color" and "Model colour" are different values. The comparison ignores case, not spelling. The CSV import is the usual way in, so keep one spelling per range there.
- **It tells same-named paints apart.** A paint with a brand code is still found by brand and code. A paint without one is found by **brand + category + name**: `White` in Base and `White` in Layer are two paints, and a row with no category only meets paints with no category. Creating or editing a paint refuses a duplicate in the same brand and category (409).
- **Filter.** `sp_ListPaints` takes `@Category`, an exact match that ignores case, used with or without the brand (`@BrandId`). A blank filter is no filter. `idx_brand_category (BrandId, Category)` (`V8`) serves the Explore path brand, then category.
- **Where it shows.** Every paint read returns it (`PaintDto`, favorites, scanner results, the Existences list, equivalents and color matches).

## Paints with no color

Varnishes, mediums and thinners are clear: the brand's chart shows no swatch for them. `V10__colorless_paints_and_spanish_names.sql` makes the color columns (`RgbR/G/B`, `LabL/A/B`, `HexCode`) nullable, instead of storing a made-up color that would make a varnish look like a match for white. A paint with no color has all of them `NULL`, and:

- it has no `ColorFamily` (the computed column returns `NULL`, so it is in no family filter and sorts last in a sort by color);
- it never appears in a color match or as an equivalent (`sp_FindEquivalentPaints` skips it, and a `NULL` color finds nothing), and its detail has an empty `topEquivalencies`;
- everything else works as for any paint: code, barcode and bottles, lookups, favorites, Existences, recipes.

The catalog import takes it from an empty `hex` and empty RGB cells; the Admin API from leaving the color out. SQL Server will not change a column an index or computed column uses, so `V10` drops `idx_lab_space`, `idx_rgb` and `ColorFamily`, changes the columns, and creates them again.

## Color family: a computed guide for the Explore filter

`Paints.ColorFamily` (`V8__paint_color_family.sql`) is a **persisted computed column** with one of `Red, Orange, Yellow, Green, Blue, Purple, Pink, Brown, White, Grey, Black`. It is worked out from `LabL/LabA/LabB`, so an imported or edited paint is classified with no one tagging it, and it can never disagree with the stored color.

- **Low chroma** (`sqrt(a² + b²) < 10`): White when `L ≥ 80`, Black when `L ≤ 25`, otherwise Grey.
- **Otherwise by hue angle** (0 to 360 degrees, `a+` is 0, `b+` is 90):

| Hue | Family |
|---|---|
| 345 to 48 | Red, or Pink when light (`L ≥ 70`) |
| 48 to 82 | Pink when light and muted (`L ≥ 70`, chroma under 35), Orange when strong and not dark (chroma ≥ 35, `L ≥ 50`), otherwise Brown |
| 82 to 100 | Yellow when `L ≥ 62`, otherwise Brown (khaki, dark ochre) |
| 100 to 115 | Yellow when `L ≥ 70`, otherwise Green (olive) |
| 115 to 185 | Green |
| 185 to 312 | Blue (teal and cyan included; pure sRGB blue is at 306) |
| 312 to 345 | Purple (violet and magenta included) |

- **It is a guide, not a measurement.** The bands were set against typical colors (a red at 40 degrees, a yellow at 96, a green at 136, a pure blue at 306, a violet at 317) and a paint near a border can land on either side. Changing a band is a new `V` migration that drops and re-adds the column.
- **Why not a stored tag.** A hand-set tag per paint would need a column in the CSV, an Admin field and someone keeping it right for thousands of paints, and would go stale when a color is corrected.
- **Not indexed on its own**: eleven values is too few to select on. It filters inside a brand or category, which `idx_brand_category` already narrows.
- The deterministic `ATN2`, `DEGREES` and `SQRT` make the column persistable; a computed `SELECT *` view needs `sp_refreshview` once, which `V8` does.

## Explore: one filter function, three lists

The Explore paint list, the Existences list and the favorites list take the same filters: brand (`@BrandId`, and `@Brand` by name for Explore), `@Category`, `@Q` (part of a name or brand code), `@Finish`, `@ColorFamily`, `@Discontinued` (1 only discontinued, 0 only paints still sold). They are defined **once**, in the inline table-valued function `dbo.fn_FilteredPaints(...)`, which returns the matching paints with every column the lists show and sort by (an explicit column list, so each paint is read once and no list joins back to `Paints`); each list procedure reads from it:

```sql
FROM [dbo].[UserPaintInventory] i
JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = i.[PaintId]
-- then x.Name, x.HexCode, x.Brand ... are used directly
```

- **It reads `Paints` and `Brands`, not the views.** Flyway creates functions before views (`fn_` sorts before `vw_`), and a function, unlike a procedure, cannot reference an object that does not exist yet. The two soft-delete rules (`IsDeleted = 0`) are repeated in it.
- **`@Q` matching.** `LIKE '%q%'` over the name and the brand code, plus the normalized code (`BrandCodeNormalized`: upper case, no spaces, dots or dashes), so `70.951`, `70951` and `70 951` all find Vallejo's 70.951. `\`, `%`, `_` and `[` in the text are escaped, so they match themselves. It is a scan inside what the other filters leave, which is fast at a few thousand paints (10 ms warm at 3,000; 80 ms at 30,000); no typo tolerance.
- **Typo-tolerant search comes in as a list of ids, not through `@Q`.** The three list procedures (`sp_ListPaints`, `sp_ListFavoritePaints`, `sp_ListInventory`) also take `@UseMatches BIT = 0` and `@Matches dbo.PaintMatchTableType READONLY` (`PaintId`, `Rank`; created by `V11`). The API asks Meilisearch which paints match the typed words and passes the answer: with `@UseMatches = 1` only those paints are listed and, with the default sort (`@Sort = 0`), the best match comes first; every other filter, the sort, the paging and the total are the same as ever, and the API leaves `@Q` NULL. When the engine is off, down or finds nothing, `@UseMatches` stays 0 and `@Q` is the plain `LIKE` above. A TVP left out of a call is an empty table, so callers that never search do not change.
- **`sp_ListPaintSearchDocuments @PaintIds`** returns what the search index holds for each active paint (brand, names, codes, the codes printed on its bottles). `@PaintIds` is a comma-separated list, NULL for every paint; a removed paint, or one of a removed brand, is not returned, which is how the index learns to drop it.
- **No `OPTION (RECOMPILE)`, and why.** The optional-filter pattern (`@X IS NULL OR col = @X`) is the case the hint is usually added for, so it was tried first, and then measured (SQL Server in a Docker container on a laptop, warm calls, milliseconds per call, 3,000 paints, which is more than the catalog's first few thousand):

| `sp_ListPaints`, 20 rows | no filter | brand + category | brand only | text `q` | color + finish, sorted by color |
|---|---|---|---|---|---|
| with `RECOMPILE`, joined back to `Paints` (first version) | 26 | 15 | 17 | 26 | 22 |
| no hint, same query | 21 | 5 | 8 | 11 | 10 |
| **no hint, rows read once (what is built)** | **18** | **3** | **6** | **10** | **8** |

  The hint compiled a plan on every call, about 10 ms here, for a plan that was no better; and which filter shape ran first after a plan-cache clear made no difference at this size. The Existences and Favorites lists (a user with 300 owned and 100 favorite paints) went from 17 to 25 ms down to 5 to 10 ms the same way. A compile per call also fills the plan cache and gives Query Store a new plan each time. Dynamic SQL (compile only the filters in use) was tried too and rejected: `sp_executesql` runs outside the procedure's ownership chain, so it needs `SELECT` on the tables, which the app login deliberately does not have.
- **When to revisit.** At **30,000** paints (ten times the expected catalog) the picture changes: the unfiltered default list took 117 ms without the hint and 47 ms with it, and a few shapes depend on which plan was compiled first. If the catalog ever grows near that, put `OPTION (RECOMPILE)` back on `sp_ListPaints` only (the lists that start from one user's rows were fine either way), or give the unfiltered browse its own simpler statement. The first page of the unfiltered list is also the one the server cache holds.
- **`@Sort`** is 0 default, 1 name, 2 brand code, 3 color; `sp_ListPaints` also takes 4 newest, 5 barcode (the first bottle's, `Barcode` column of the list) and 6 brand, and `@Reverse BIT = 0`, which turns the chosen order round (every key ascending becomes descending, ties still end on the paint id). Default is each list's own order: the catalog by brand, `Position`, code and name; Existences newest added first; favorites newest saved first. Color order is rainbow (red, orange, yellow, green, blue, purple, pink, brown, white, grey, black), light to dark inside each family.
- **Marks on the catalog list.** `sp_ListPaints` takes an optional `@UserId`: it then returns `IsFavorite` and `InExistences` for each paint, and `@Owned` and `@Favorite` (1 only those, 0 only the others) filter on them. The cached anonymous page is read with `@UserId = NULL` and marked afterwards by `sp_GetPaintFlags`, which takes the page's ids as a comma-separated list (`STRING_SPLIT`) and returns the marks of the user's rows only. See [caching-strategy.md](../architecture/caching-strategy.md).
- **Existences also takes `@Favorite`, favorites also take `@Owned`**, so "the favorites I do not own yet" is a filter, not a second screen.
- **The two Explore levels above the list** are `sp_ListExploreBrands` (every active brand with `PaintCount` and `CategoryCount`, a `LEFT JOIN` so a brand without paints is listed with 0) and `sp_ListExploreCategories` (the brand, then its categories with a count and up to five preview colors, from a `ROW_NUMBER` over the brand's own order and `STRING_AGG`; no brand row means the brand does not exist). Both cost about 2 ms at 3,000 paints and are not in the server cache. Paints without a category are in the brand's count and in the full list, not in a category tile.

## Top paint equivalencies: a view, capped at 3

The paint detail view (screen 1's `Sidebar`/`Dialog` in [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#1-explore--localeexplore-public)) shows a paint's closest matches in *other* brands — "similar in other brands," not the full `PaintEquivalencies` table for that paint, which can have many rows. Capped at the **top 3 by confidence** (lowest `DeltaE`), with the equivalent paint's name and brand — exactly what the UI needs, computed once as a view rather than reimplemented per caller. (The paint detail route itself asks `sp_FindEquivalentPaints` live for the closest **5** in other brands, so it also works for a paint this view has not ranked yet.):

> **Superseded:** equivalents are now worked out when asked for, with `sp_FindEquivalentPaints`, not stored. The `PaintEquivalencies` table, this view and `sp_GetTopEquivalencies` still exist but nothing fills them.

```sql
-- database/repeatable/Views/R__vw_TopPaintEquivalencies.sql
CREATE OR ALTER VIEW [dbo].[vw_TopPaintEquivalencies] AS
SELECT
    pe.[SourcePaintId],
    ep.[Id]   AS [EquivalentPaintId],
    ep.[Name] AS [EquivalentPaintName],
    b.[Name]  AS [EquivalentPaintBrand],
    pe.[DeltaE],
    -- Same linear ΔE→confidence mapping MatchColor.cs uses for camera color-match results
    -- (see backend-architecture.md) — one formula, not two, so "94% match" means the same
    -- thing whether it came from a camera capture or an equivalencies lookup.
    CAST(ROUND(100 - (pe.[DeltaE] * 10.0), 0) AS INT) AS [ConfidencePercent],
    ROW_NUMBER() OVER (PARTITION BY pe.[SourcePaintId] ORDER BY pe.[DeltaE] ASC) AS [Rank]
FROM [dbo].[PaintEquivalencies] pe
JOIN [dbo].[vw_ActivePaints] ep ON ep.[Id] = pe.[EquivalentPaintId]
JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = ep.[BrandId];
```

```sql
-- database/repeatable/StoredProcedures/R__sp_GetTopEquivalencies.sql
CREATE OR ALTER PROCEDURE [dbo].[sp_GetTopEquivalencies]
    @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [EquivalentPaintId], [EquivalentPaintName], [EquivalentPaintBrand], [DeltaE], [ConfidencePercent]
    FROM [dbo].[vw_TopPaintEquivalencies]
    WHERE [SourcePaintId] = @PaintId AND [Rank] <= 3
    ORDER BY [Rank];
END
```

Confidence is `100 - ΔE × 10`, and `sp_FindEquivalentPaints` stops it at 0.

## Color difference: ΔE2000

Every color comparison in Colorly — camera matches and brand equivalents, both through `sp_FindEquivalentPaints`, — uses **CIEDE2000**, one function for both, so a "94% match" means the same thing everywhere. ΔE2000 replaced the earlier ΔE76 (straight-line Lab distance), which ranks blues, near-greys and saturated colors less like the eye does (see [camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/camera-color-extraction.md#how-closest-is-measured-δe2000)).

```sql
-- database/repeatable/Functions/R__fn_DeltaE2000.sql — CIEDE2000 (Sharma, Wu & Dalal 2005), kL = kC = kH = 1
CREATE OR ALTER FUNCTION [dbo].[fn_DeltaE2000]
    (@L1 FLOAT, @a1 FLOAT, @b1 FLOAT, @L2 FLOAT, @a2 FLOAT, @b2 FLOAT)
RETURNS FLOAT
WITH SCHEMABINDING
AS
BEGIN
    DECLARE @p25 FLOAT = POWER(CAST(25 AS FLOAT), 7);
    DECLARE @Cbar FLOAT = (SQRT(@a1 * @a1 + @b1 * @b1) + SQRT(@a2 * @a2 + @b2 * @b2)) / 2;
    DECLARE @G FLOAT = 0.5 * (1 - SQRT(POWER(@Cbar, 7) / (POWER(@Cbar, 7) + @p25)));
    DECLARE @a1p FLOAT = (1 + @G) * @a1, @a2p FLOAT = (1 + @G) * @a2;
    DECLARE @C1p FLOAT = SQRT(@a1p * @a1p + @b1 * @b1), @C2p FLOAT = SQRT(@a2p * @a2p + @b2 * @b2);
    DECLARE @h1p FLOAT = CASE WHEN @a1p = 0 AND @b1 = 0 THEN 0 ELSE DEGREES(ATN2(@b1, @a1p)) END;
    DECLARE @h2p FLOAT = CASE WHEN @a2p = 0 AND @b2 = 0 THEN 0 ELSE DEGREES(ATN2(@b2, @a2p)) END;
    IF @h1p < 0 SET @h1p += 360;
    IF @h2p < 0 SET @h2p += 360;

    DECLARE @dLp FLOAT = @L2 - @L1, @dCp FLOAT = @C2p - @C1p, @dhDeg FLOAT = 0;
    IF @C1p * @C2p <> 0
        SET @dhDeg = CASE WHEN ABS(@h2p - @h1p) <= 180 THEN @h2p - @h1p
                        WHEN @h2p - @h1p > 180 THEN @h2p - @h1p - 360
                        ELSE @h2p - @h1p + 360 END;
    DECLARE @dHp FLOAT = 2 * SQRT(@C1p * @C2p) * SIN(RADIANS(@dhDeg / 2));

    DECLARE @Lbp FLOAT = (@L1 + @L2) / 2, @Cbp FLOAT = (@C1p + @C2p) / 2, @hbp FLOAT;
    SET @hbp = CASE WHEN @C1p * @C2p = 0 THEN @h1p + @h2p
                    WHEN ABS(@h1p - @h2p) <= 180 THEN (@h1p + @h2p) / 2
                    WHEN @h1p + @h2p < 360 THEN (@h1p + @h2p + 360) / 2
                    ELSE (@h1p + @h2p - 360) / 2 END;

    DECLARE @T FLOAT = 1 - 0.17 * COS(RADIANS(@hbp - 30)) + 0.24 * COS(RADIANS(2 * @hbp))
                         + 0.32 * COS(RADIANS(3 * @hbp + 6)) - 0.20 * COS(RADIANS(4 * @hbp - 63));
    DECLARE @dTheta FLOAT = 30 * EXP(-POWER((@hbp - 275) / 25, 2));
    DECLARE @RC FLOAT = 2 * SQRT(POWER(@Cbp, 7) / (POWER(@Cbp, 7) + @p25));
    DECLARE @SL FLOAT = 1 + (0.015 * POWER(@Lbp - 50, 2)) / SQRT(20 + POWER(@Lbp - 50, 2));
    DECLARE @SC FLOAT = 1 + 0.045 * @Cbp;
    DECLARE @SH FLOAT = 1 + 0.015 * @Cbp * @T;
    DECLARE @RT FLOAT = -SIN(RADIANS(2 * @dTheta)) * @RC;

    RETURN SQRT(POWER(@dLp / @SL, 2) + POWER(@dCp / @SC, 2) + POWER(@dHp / @SH, 2)
                + @RT * (@dCp / @SC) * (@dHp / @SH));
END
```

```sql
-- database/repeatable/Functions/R__fn_RGBtoLAB.sql — sRGB (0-255) to CIELAB, D65 white point
CREATE OR ALTER FUNCTION [dbo].[fn_RGBtoLAB] (@R INT, @G INT, @B INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    WITH lin AS (       -- undo the sRGB gamma curve
        SELECT
            CASE WHEN @R / 255.0E0 <= 0.04045 THEN @R / 255.0E0 / 12.92E0 ELSE POWER((@R / 255.0E0 + 0.055E0) / 1.055E0, 2.4E0) END AS r,
            CASE WHEN @G / 255.0E0 <= 0.04045 THEN @G / 255.0E0 / 12.92E0 ELSE POWER((@G / 255.0E0 + 0.055E0) / 1.055E0, 2.4E0) END AS g,
            CASE WHEN @B / 255.0E0 <= 0.04045 THEN @B / 255.0E0 / 12.92E0 ELSE POWER((@B / 255.0E0 + 0.055E0) / 1.055E0, 2.4E0) END AS b
    ),
    xyz AS (            -- linear RGB to XYZ, divided by the D65 white point
        SELECT
            (0.4124564E0 * r + 0.3575761E0 * g + 0.1804375E0 * b) / 0.95047E0 AS x,
            (0.2126729E0 * r + 0.7151522E0 * g + 0.0721750E0 * b)             AS y,
            (0.0193339E0 * r + 0.1191920E0 * g + 0.9503041E0 * b) / 1.08883E0 AS z
        FROM lin
    ),
    f AS (
        SELECT
            CASE WHEN x > 0.008856E0 THEN POWER(x, 1.0E0 / 3) ELSE 7.787E0 * x + 16.0E0 / 116 END AS fx,
            CASE WHEN y > 0.008856E0 THEN POWER(y, 1.0E0 / 3) ELSE 7.787E0 * y + 16.0E0 / 116 END AS fy,
            CASE WHEN z > 0.008856E0 THEN POWER(z, 1.0E0 / 3) ELSE 7.787E0 * z + 16.0E0 / 116 END AS fz
        FROM xyz
    )
    SELECT 116 * fy - 16 AS [L], 500 * (fx - fy) AS [A], 200 * (fy - fz) AS [B]
    FROM f;
```

```sql
-- database/repeatable/StoredProcedures/R__sp_FindEquivalentPaints.sql — camera color match
CREATE OR ALTER PROCEDURE [dbo].[sp_FindEquivalentPaints]
    @RgbR INT, @RgbG INT, @RgbB INT,
    @TargetBrandId INT = NULL,         -- recipe conversion: only paints of this brand
    @ExcludeBrandId INT = NULL,        -- paint detail: the paint's own brand
    @Take INT = 10
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @L FLOAT, @A FLOAT, @B FLOAT;
    SELECT @L = [L], @A = [A], @B = [B] FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB);  -- inline table-valued function, sRGB D65

    SELECT TOP (@Take) m.[PaintId], m.[Brand], m.[Name], m.[HexCode], m.[IsDiscontinued], m.[DeltaE],
           CAST(CASE WHEN m.[DeltaE] >= 10 THEN 0 ELSE ROUND(100 - (m.[DeltaE] * 10.0), 0) END AS INT) AS [Confidence],
           CASE WHEN m.[DeltaE] <= 1 THEN 'Imperceptible'                         -- enum keys, never display text
                WHEN m.[DeltaE] <= 2 THEN 'ExcellentMatch'                        -- (see localization-strategy.md)
                WHEN m.[DeltaE] <= 5 THEN 'GoodMatch'
                ELSE 'PoorMatch' END AS [MatchQuality]
    FROM (
        SELECT p.[Id] AS [PaintId], b.[Name] AS [Brand], p.[Name], p.[HexCode], p.[IsDiscontinued],
               [dbo].[fn_DeltaE2000](@L, @A, @B, p.[LabL], p.[LabA], p.[LabB]) AS [DeltaE]
        FROM [dbo].[vw_ActivePaints] p
        JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
        WHERE p.[LabL] IS NOT NULL AND @RgbR IS NOT NULL          -- a paint with no color is never a match
          AND (@TargetBrandId IS NULL OR p.[BrandId] = @TargetBrandId)
          AND (@ExcludeBrandId IS NULL OR p.[BrandId] <> @ExcludeBrandId)
    ) m
    ORDER BY m.[DeltaE], m.[PaintId];
END
```

- **Cost**: ΔE2000 is computed for every active paint on each call, about 21 ms for 2,000 paints on a laptop, well within the < 200 ms target. Caching ([caching-strategy.md](../architecture/caching-strategy.md)) is not built and not needed yet.
- **Thresholds**: about 1 = barely noticeable, 2 = very close, 5 = a visible but acceptable substitute. There is no cut-off: the closest paints are always returned, and `MatchQuality` is `PoorMatch` above 5 so the app can say there is no close match. Re-check the buckets against real captures in the setup spike.
- **Equivalents**: worked out when asked for, so a formula change needs no recalculation of stored data.
- **Tests**: `fn_DeltaE2000` is checked in `Colorly.Api.IntegrationTests` against the 34 published reference pairs from Sharma et al. (2005), to 4 decimal places ([testing-strategy.md](../testing/testing-strategy.md)).

## Recipe visibility: owner only

Every recipe is private to the user who created it. There is no public flag, no public view and no search index of recipes, so there is exactly one rule to enforce, in one place:

- **Every recipe read is scoped to the caller inside the stored procedure** — `sp_ListUserRecipes` and `sp_GetRecipeById` both take `@UserId` and filter `WHERE [UserId] = @UserId` against `vw_ActiveRecipes`. The handler passes the caller's `oid` from the token, never a user id from the request.
- **One exception: an Admin** can read any recipe by id (support, and investigating a report about an account). `sp_GetRecipeById` takes `@IsAdmin BIT` and skips the owner filter when it's set; the handler sets it from the token's role claim.
- **Not found, not forbidden.** A recipe id that exists but belongs to someone else returns **404**, exactly like an id that never existed, so ids can't be enumerated to learn which exist. The procedure simply returns no row; there is no separate ownership branch that could leak a 403.
- **Writes are scoped the same way**: `sp_UpdateRecipe` and `sp_DeleteRecipe` include `AND [UserId] = @UserId` in their `WHERE` clause and report zero affected rows as not found.

`ConvertRecipe` reads the recipe through the same owner-scoped `sp_GetRecipeById`, so a user can only convert their own recipes.

### Reading, updating and deleting a recipe

```sql
-- database/repeatable/StoredProcedures/R__sp_GetRecipeById.sql — two result sets: the recipe, then its ingredients
CREATE OR ALTER PROCEDURE [dbo].[sp_GetRecipeById]
    @RecipeId INT,
    @UserId NVARCHAR(450),
    @IsAdmin BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    -- MissingIngredients: the lines hidden because an Admin deleted their paint. The lines stay in the table
    -- (the purge removes them later); saving the recipe replaces them all, and the count goes with them.
    SELECT r.[Id], r.[UserId], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt],
           (SELECT COUNT(*) FROM [dbo].[RecipeIngredients] i
            JOIN [dbo].[Paints] p ON p.[Id] = i.[PaintId]
            WHERE i.[RecipeId] = r.[Id] AND p.[IsDeleted] = 1) AS [MissingIngredients]
    FROM [dbo].[vw_ActiveRecipes] r
    WHERE r.[Id] = @RecipeId AND (r.[UserId] = @UserId OR @IsAdmin = 1);

    -- A deleted paint is hidden here, so the remaining ratios no longer add up to 1; the owner fixes that when editing.
    SELECT i.[PaintId], i.[Ratio], i.[Order], p.*, b.[Name] AS [Brand]
    FROM [dbo].[RecipeIngredients] i
    JOIN [dbo].[vw_ActiveRecipes] r ON r.[Id] = i.[RecipeId]
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = i.[PaintId]
    JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    WHERE r.[Id] = @RecipeId AND (r.[UserId] = @UserId OR @IsAdmin = 1)
    ORDER BY i.[Order];
END
```

```sql
-- database/repeatable/StoredProcedures/R__sp_UpdateRecipe.sql — returns AffectedRows; 0 means "not found" (404)
CREATE OR ALTER PROCEDURE [dbo].[sp_UpdateRecipe]
    @RecipeId INT,
    @UserId NVARCHAR(450),
    @Name NVARCHAR(MAX),          -- MAX so a value over the column size fails instead of being cut
    @Description NVARCHAR(MAX) = NULL,
    @Ingredients [dbo].[RecipeIngredientTableType] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Rows INT;
    BEGIN TRANSACTION;

    BEGIN TRY
        UPDATE [dbo].[PaintRecipes]
        SET [Name] = @Name, [Description] = @Description, [UpdatedAt] = GETUTCDATE()
        WHERE [Id] = @RecipeId AND [UserId] = @UserId AND [IsDeleted] = 0;
        SET @Rows = @@ROWCOUNT;

        IF @Rows = 1
        BEGIN
            DELETE FROM [dbo].[RecipeIngredients] WHERE [RecipeId] = @RecipeId;
            INSERT INTO [dbo].[RecipeIngredients] ([RecipeId], [PaintId], [Ratio], [Order])
            SELECT @RecipeId, [PaintId], [Ratio], [Order] FROM @Ingredients;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Rows AS [AffectedRows];
END
```

```sql
-- database/repeatable/StoredProcedures/R__sp_DeleteRecipe.sql — soft delete, owner only; returns AffectedRows
CREATE OR ALTER PROCEDURE [dbo].[sp_DeleteRecipe] @RecipeId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[PaintRecipes]
    SET [IsDeleted] = 1, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @RecipeId AND [UserId] = @UserId AND [IsDeleted] = 0;
    SELECT @@ROWCOUNT AS [AffectedRows];
END
```

## Favorite paints

`UserFavorites` is a list of **paints** a user has starred (the heart on a paint card), not recipes. Three small procedures:

```sql
-- database/repeatable/StoredProcedures/R__sp_AddFavoritePaint.sql
-- Idempotent. Returns whether the paint exists in the catalog, so the API can answer 404 for one that doesn't.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddFavoritePaint] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;

    IF @PaintExists = 1 AND NOT EXISTS (SELECT 1 FROM [dbo].[UserFavorites] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
        INSERT INTO [dbo].[UserFavorites] ([UserId], [PaintId]) VALUES (@UserId, @PaintId);

    SELECT @PaintExists AS [PaintExists];
END

-- database/repeatable/StoredProcedures/R__sp_RemoveFavoritePaint.sql — a hard delete, see "Soft-delete audit"
CREATE OR ALTER PROCEDURE [dbo].[sp_RemoveFavoritePaint] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[UserFavorites] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
END

-- database/repeatable/StoredProcedures/R__sp_ListFavoritePaints.sql
-- First result: one page of favorites, newest first unless @Sort says otherwise. Second result: how many pass the filters.
-- Filters as in fn_FilteredPaints, plus @Owned (1 = only paints in the user's Existences, 0 = only the others).
-- @Sort: 0 newest saved, 1 name, 2 brand code, 3 color (by family, then light to dark).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListFavoritePaints] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 20,
    @BrandId INT = NULL, @Category NVARCHAR(64) = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Owned BIT = NULL, @Sort TINYINT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT x.[Id], x.[BrandId], x.[Brand], x.[Name], x.[NameEs], x.[BrandCode], x.[Category], x.[Finish], x.[ColorFamily],
           x.[HexCode], x.[RgbR], x.[RgbG], x.[RgbB], x.[ReleasedYear], x.[IsDiscontinued], f.[SavedAt]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = f.[PaintId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = f.[UserId] AND i.[PaintId] = f.[PaintId]
    WHERE f.[UserId] = @UserId
      AND (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @Sort = 1 THEN x.[Name] END,
        CASE WHEN @Sort = 2 THEN x.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 3 THEN CASE x.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 THEN x.[LabL] END DESC,
        CASE WHEN @Sort = 0 THEN f.[SavedAt] END DESC,
        x.[Name], x.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = f.[PaintId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = f.[UserId] AND i.[PaintId] = f.[PaintId]
    WHERE f.[UserId] = @UserId
      AND (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL));
END
```

- A paint an Admin later **removes** from the catalog (`IsDeleted = 1`) silently drops out of every favorites list through the `vw_ActivePaints` join; nothing needs to clean up `UserFavorites`.
- A **discontinued** paint (`IsDiscontinued = 1`) stays in the list and shows its "Discontinued" tag, which is exactly when a painter wants to find its equivalents.

## Paint packages: one paint, several bottles

A **paint** is a color in a brand's range (Vallejo Model Color 70.951 White). A **package** is a bottle it is sold in. Most paints come in one size, so most have one package or none. Primers and auxiliary products (varnishes, thinners) come in several (17, 60 and 250 ml), each with **its own barcode** and often **its own printed code**: Vallejo's Black Primer is `70.602` at 17 ml and `73.602` at 60 ml. Colors, favorites, Existences and recipes stay per paint; the size only matters when a bottle is scanned or its code is typed.

| Column | Meaning |
|---|---|
| `VolumeMl` | Millilitres, `DECIMAL(6,1)`, above 0; `NULL` when not known (rows moved from the old `Paints.Barcode` start this way). One bottle per size per paint (`ux_package_paint_volume`) |
| `PackageCode` | The code printed on this bottle when it differs from the paint's `BrandCode` (`73.602`). Normalized like `BrandCode` into `PackageCodeNormalized` and searched by the same code lookup |
| `Barcode` | Normalized EAN-13/EAN-8, unique across all bottles (`ux_package_barcode`): one barcode is one bottle |
| `BarcodeDerived` | `1` when the catalog import worked the barcode out from the brand's code instead of reading it from a bottle (see below) |

**Why not a size on `Paints`, or only on the barcode.** A size column on `Paints` can't hold two sizes of one paint. A size that lives only next to a barcode can't be recorded for a bottle whose barcode isn't known. So the size, the printed code and the barcode live on the bottle.

**Reading.** `sp_FindPaintByBarcode` returns the paint and the matched bottle (`MatchedVolumeMl`, `MatchedPackageCode`). `sp_FindPaintsByBrandCode` matches the paint's `BrandCode` *or* a bottle's `PackageCode`, so a photo or a typed `73.602` finds the 70.602 primer and says it is the 60 ml bottle. `sp_ListPaintPackages` lists a paint's bottles for the detail view and the Admin form. The lists (Explore, Favorites, Existences) carry no bottles.

**Writing.**

- Admin create and edit (`sp_CreatePaint`, `sp_UpdatePaint`) take the whole set as a `dbo.PaintPackageTableType` table-valued parameter; an edit **replaces** the paint's bottles. An Admin saving a barcode counts as confirming it, so it is no longer "derived".
- The catalog import (`sp_UpsertPaint`) handles **one bottle per CSV line** and never touches the paint's other bottles. It updates the bottle with that barcode, else with that size, else the one of unknown size, and adds one when none fits. A blank cell never erases a stored value.

**Derived barcodes (Vallejo).** Vallejo's EAN-13 follows its product code: `8429551` + the five digits of the code without the dot + the check digit (`70.951` becomes `8429551709514`). When a Vallejo line has no barcode, the import computes it (`Colorly.Core/VallejoBarcodes.cs`) from the line's `packageCode`, else its `brandCode`, and stores it with `BarcodeDerived = 1`. The formula is confirmed on the standard 17/18 ml Model Color, Model Air, Game Color, Xpress Color, Game Air and Surface Primer ranges; for 60 and 250 ml bottles it is a guess until a bottle has been scanned. Therefore a derived barcode only **fills** a bottle that has none, never replaces a real one, is dropped when another paint already has it, and is replaced by a real barcode from a later file. Monument's `MPA-001` to `MPA-075` are derived the same way (`Colorly.Core/MonumentBarcodes.cs`); its other ranges have no rule. AK's 3rd Generation codes are derived in blocks (`Colorly.Core/AkBarcodes.cs`), and so are Green Stuff World's 1656 to 2639 and 2985 to 4148 (`Colorly.Core/GreenStuffWorldBarcodes.cs`). Citadel's barcodes do not follow its codes, so only the ones in the file are stored. Nothing else in the catalog depends on the flag; it tells an Admin which barcodes still need a real bottle to confirm them.

**Migration `V9`.** Creates the table, moves every stored `Paints.Barcode` to a bottle of unknown size (no scan stops working), drops the old column and its index and refreshes `vw_ActivePaints`. The API no longer sends `barcode` on a paint; it sends `packages` (see [api-contract.md](../api/api-contract.md)).

## Existences: the user's paint stock

`UserPaintInventory` holds the paints a user owns, filled mostly by the phone scanner (design: [existences.md](../architecture/existences.md)). Like favorites it's private to its user and every procedure takes the caller's `@UserId`.

```sql
-- database/repeatable/StoredProcedures/R__sp_FindPaintByBarcode.sql — @Barcode arrives already normalized by the API.
-- The paint that has a bottle with this barcode, and which bottle it is (size and printed code).
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintByBarcode] @Barcode NVARCHAR(14), @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory],
           pk.[VolumeMl] AS [MatchedVolumeMl], pk.[PackageCode] AS [MatchedPackageCode]
    FROM [dbo].[PaintPackages] pk
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = pk.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE pk.[Barcode] = @Barcode;
END

-- database/migrations/V2__add_code_list_type.sql
CREATE TYPE [dbo].[CodeListTableType] AS TABLE ([Code] NVARCHAR(32) NOT NULL);

-- database/repeatable/StoredProcedures/R__sp_FindPaintsByBrandCode.sql — used by OCR (every candidate token, up to 50) and manual entry (one).
-- No per-brand rules: tokens that aren't product codes (volumes, lot numbers) simply match nothing.
-- A code matches the paint's own BrandCode, or the code printed on one of its bottles (Vallejo's 60 ml primer says
-- 73.602, the paint is 70.602); a bottle that matched says so in MatchedVolumeMl and MatchedPackageCode.
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintsByBrandCode]
    @Codes [dbo].[CodeListTableType] READONLY,   -- normalized: upper case, no spaces/dots/dashes
    @BrandId INT = NULL,                         -- manual entry: the chosen brand; OCR: NULL
    @PreferredBrandId INT = NULL,                -- OCR: a brand whose name appeared in the text ranks first
    @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (10) p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory],
           pk.[VolumeMl] AS [MatchedVolumeMl], pk.[PackageCode] AS [MatchedPackageCode]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[PaintPackages] pk ON pk.[PaintId] = p.[Id]
        AND pk.[PackageCodeNormalized] IN (SELECT [Code] FROM @Codes)
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE (p.[BrandCodeNormalized] IN (SELECT [Code] FROM @Codes) OR pk.[Id] IS NOT NULL)
      AND (@BrandId IS NULL OR p.[BrandId] = @BrandId)
    ORDER BY CASE WHEN p.[BrandId] = @PreferredBrandId THEN 0 ELSE 1 END, b.[Name], p.[Name], pk.[VolumeMl];
END

-- database/repeatable/StoredProcedures/R__sp_AddToInventory.sql
-- Idempotent. Returns whether the paint exists in the catalog, so the API can answer 404 for one that doesn't.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddToInventory] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;

    IF @PaintExists = 1 AND NOT EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
        INSERT INTO [dbo].[UserPaintInventory] ([UserId], [PaintId]) VALUES (@UserId, @PaintId);

    SELECT @PaintExists AS [PaintExists];
END

-- database/repeatable/StoredProcedures/R__sp_RemoveFromInventory.sql — a hard delete, see "Soft-delete audit"
CREATE OR ALTER PROCEDURE [dbo].[sp_RemoveFromInventory] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
END

-- database/repeatable/StoredProcedures/R__sp_ListInventory.sql
-- First result: one page of Existences, newest first unless @Sort says otherwise. Second result: how many pass the filters.
-- Filters as in fn_FilteredPaints, plus @Favorite (1 = only favorites, 0 = only the others).
-- @Sort: 0 newest added, 1 name, 2 brand code, 3 color (by family, then light to dark).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListInventory] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 50,
    @BrandId INT = NULL, @Category NVARCHAR(64) = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Favorite BIT = NULL, @Sort TINYINT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT x.[Id] AS [PaintId], x.[Name], x.[HexCode], x.[BrandCode], x.[Category], x.[Finish], x.[ColorFamily],
           x.[IsDiscontinued], x.[Brand], i.[AddedAt],
           CAST(CASE WHEN f.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsFavorite]
    FROM [dbo].[UserPaintInventory] i
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = i.[PaintId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = i.[UserId] AND f.[PaintId] = i.[PaintId]
    WHERE i.[UserId] = @UserId
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @Sort = 1 THEN x.[Name] END,
        CASE WHEN @Sort = 2 THEN x.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 3 THEN CASE x.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 THEN x.[LabL] END DESC,
        CASE WHEN @Sort = 0 THEN i.[AddedAt] END DESC,
        x.[Name], x.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[UserPaintInventory] i
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = i.[PaintId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = i.[UserId] AND f.[PaintId] = i.[PaintId]
    WHERE i.[UserId] = @UserId
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL));
END
```

- **Favorite and owned are independent.** A paint can be owned, favorited, both or neither; the heart on an Existences row writes to `UserFavorites` through the normal favorite-paint procedures.
- A paint **removed from the catalog** drops out of everyone's Existences through `vw_ActivePaints` (the row stays, invisible, like favorites). A **discontinued** paint stays and shows its tag.
- `PaintPackages.Barcode` and `Paints.BrandCode` are only useful if the catalog import fills them; see [database-seeding.md](../workflows/database-seeding.md) and the open item in [existences.md](../architecture/existences.md#data).
- The unique indexes (brand code, barcode, size) also apply to soft-deleted paints, so re-importing a paint that was removed must restore the old row (`sp_UpsertPaint` does, by matching on brand + brand code) rather than insert a second one.

## Soft-delete filtering: query the views, not the tables

Dapper has no EF-style global query filter — a raw `SELECT * FROM Paints` doesn't know to exclude `IsDeleted = 1` rows, and nothing stops a new stored procedure from forgetting the `WHERE` clause. Rather than relying on every author remembering it, the filter is baked into a view once:

```sql
-- database/repeatable/Views/R__vw_ActivePaints.sql
CREATE OR ALTER VIEW [dbo].[vw_ActivePaints] AS
SELECT * FROM [dbo].[Paints] WHERE [IsDeleted] = 0;

-- database/repeatable/Views/R__vw_ActiveUsers.sql
CREATE OR ALTER VIEW [dbo].[vw_ActiveUsers] AS
SELECT * FROM [dbo].[Users] WHERE [IsDeleted] = 0;

-- database/repeatable/Views/R__vw_ActiveRecipes.sql
CREATE OR ALTER VIEW [dbo].[vw_ActiveRecipes] AS
SELECT * FROM [dbo].[PaintRecipes] WHERE [IsDeleted] = 0;

-- database/repeatable/Views/R__vw_ActiveBrands.sql
CREATE OR ALTER VIEW [dbo].[vw_ActiveBrands] AS
SELECT * FROM [dbo].[Brands] WHERE [IsDeleted] = 0;
```

**Convention: every read-only stored procedure selects from `vw_ActivePaints`/`vw_ActiveUsers`/`vw_ActiveRecipes`/`vw_ActiveBrands`, never the base tables directly.** Writes (`INSERT`/`UPDATE`, including the soft-delete itself) still target the base table — a view over a single table with no `WITH CHECK OPTION` complexity is updatable, but going through the base table for writes keeps intent obvious. This is a one-line change per new read procedure (`FROM Paints` → `FROM vw_ActivePaints`) instead of a `WHERE IsDeleted = 0` that's easy to omit, and it's the enforcement point a `cqrs-reviewer` agent pass (see [../claude-code/claude-code-setup.md](../claude-code/claude-code-setup.md)) can check for mechanically: any repeatable stored procedure selecting directly from `Paints`, `Users`, `PaintRecipes`, or `Brands` is the review flag. (`sp_UpsertUser` is a documented exception, see above; so are `sp_SearchUsers` and `sp_GetUserById`, which read `Users` because an Admin must see suspended and erased accounts.)

`PaintEquivalencies`/`RecipeIngredients`/`UserFavorites`/`UserPaintInventory` are the tables with no soft-delete column, and deliberately so: they're child/join rows with no independent existence (an ingredient row is meaningless without its recipe, a favorite or an owned paint is a list toggle, not user-generated content someone might want restored or need an audit trail for) — see "Soft-delete audit: what gets one, what doesn't" below for the full reasoning. A `PaintRecipes` row belonging to a suspended user is still in the table; the user just can't use the app while suspended.

## Soft-delete audit: what gets one, what doesn't

Every removal a user or Admin can trigger in this app, and how it's actually implemented — added here because "make sure deletions are soft-delete" is easy to state and easy to apply inconsistently:

| Action | Mechanism | Table/column |
|---|---|---|
| Admin suspends a user | Soft delete | `Users.IsDeleted = 1`, via `sp_SuspendUser` (below). Their recipes, favorites and Existences are untouched, so restoring the account restores everything |
| User self-erasure (GDPR) | Soft delete + anonymize | `Users.IsDeleted = 1` + PII columns overwritten, everything they made or listed hard-deleted, via `sp_EraseUser` — see [../auth/authentication-strategy.md](../auth/authentication-strategy.md#gdpr-erasure-anonymize-dont-just-suspend) |
| Admin discontinues a paint | Soft delete (business-meaning flag, not removal) | `Paints.IsDiscontinued = 1` |
| Admin removes a paint from the catalog | Soft delete | `Paints.IsDeleted = 1` |
| Admin retires a brand from new-item pickers | Neither — a business-meaning flag, not a delete | `Brands.IsActive = 0` (mirrors `Paints.IsDiscontinued`'s reasoning — a retired brand's existing paints/recipes keep their FK, it just stops appearing as an option going forward) |
| Admin removes a brand entirely (mis-entered, duplicate) | Soft delete | `Brands.IsDeleted = 1` |
| Owner deletes their own recipe | Soft delete | `PaintRecipes.IsDeleted = 1`, via `sp_DeleteRecipe` (owner-scoped, see "Recipe visibility" above) |
| User un-favorites a paint | **Hard delete** (deliberate exception) | `DELETE FROM UserFavorites`, via `sp_RemoveFavoritePaint` |
| User removes a paint from Existences | **Hard delete** (deliberate exception) | `DELETE FROM UserPaintInventory`, via `sp_RemoveFromInventory` |
| Owner deletes their own project | Soft delete | `Projects.IsDeleted = 1`, via `sp_DeleteProject`; its steps stay with it |
| User takes a paint off the shopping list, or buys it | **Hard delete** (a list entry, not content) | `DELETE FROM ShoppingListItems` |
| A recipe's ingredient rows, when the recipe itself is soft-deleted | **Left as-is, not separately soft-deleted** | `RecipeIngredients` — invisible anyway once `vw_ActiveRecipes` excludes the parent |

**Why `UserFavorites` and `UserPaintInventory` stay hard-deletable**: neither is user-generated content — a favorite is a preference toggle (♥ / not ♥) and an owned paint is a checklist entry, with no audit or "what did this used to say" value in keeping a row around. The line this project draws: **soft-delete applies to content someone authored** (a recipe) and to **account-level state** (a user), not to a relationship toggle.

**Why `RecipeIngredients` needs nothing of its own**: it has no independent visibility — every read path reaches it through its parent `PaintRecipes` row, and `vw_ActiveRecipes` already hides a soft-deleted recipe's ingredients as a side effect. Giving it its own `IsDeleted` would be a flag nothing ever checks.

**Erasing an account is the exception:** `sp_EraseUser` deletes the person's recipes and projects for good, because a name or a note they wrote can itself be personal, and an erasure request does not want a way back.

### Admin audit log

`AdminAuditLog` (V15) has one row per Admin request that changes something: `OccurredAt`, `UserId`, `Action` (the route's name), `Path`, `StatusCode`. It has no foreign key to `Users`, so a record outlives the account. `sp_RecordAdminAction` adds a row and deletes up to 100 older than a year; `sp_ListAdminActions` pages them. See [admin.md](../workflows/admin.md#who-changed-what).

### Shopping list, low stock and projects

Added in V16. Private to one person, with a maximum in `PersonalLimits` that the procedures enforce.

| Table | Holds | Notes |
|---|---|---|
| `ShoppingListItems` | `UserId`, `PaintId`, `Quantity`, `AddedAt` | One row per paint. `sp_BuyShoppingListItem` moves the pots to Existences in one transaction |
| `UserPaintInventory.IsLow` | "Running low" | `sp_SetLowStock` also adds the paint to the shopping list; buying it clears the mark |
| `Projects` | `Name`, `Notes`, dates, `IsDeleted` | Deleted rows count toward a second maximum, four times the first, as recipes do |
| `ProjectSteps` | `Order`, `Stage`, `PaintId` or `RecipeId`, `Note`, `IsDone` | Saving a project replaces all its steps (`sp_SaveProject`). A step has a paint or a recipe, never both |

See [shopping-list.md](../workflows/shopping-list.md) and [projects.md](../workflows/projects.md).

### Suspending a user

```sql
-- database/repeatable/StoredProcedures/R__sp_SuspendUser.sql
CREATE OR ALTER PROCEDURE [dbo].[sp_SuspendUser]
    @UserId NVARCHAR(450),
    @SuspendedBy NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [IsDeleted] = 1, [UpdatedBy] = @SuspendedBy, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId;
END
```

A suspended user is no longer a valid user: the API rejects every request they make (see [authentication-strategy.md](../auth/authentication-strategy.md#first-sign-in-creating-the-users-row)). A single update, no cascade. The earlier version also soft-deleted the user's comments in the same transaction; with comments gone there's nothing else visible to other users that a suspension needs to hide, since recipes are already private.

**Restoring** (`sp_RestoreUser`, `POST /api/v1/admin/users/{id}/restore`) sets `IsDeleted = 0` again, unless the account was erased: `sp_EraseUser` sets `Users.ErasedAt` (V12, which also marked the accounts erased before it), and an erased account stays blocked, because its personal data is gone. The procedure returns `Restored`, `Erased` or `NotFound`; restoring an active account is `Restored` and changes nothing.

### Erasing an account (GDPR)

`sp_EraseUser`, one transaction:

- **`Users`:** the email and username become placeholders, the photo path is cleared, and `IsDeleted` and `ErasedAt` are set. The row stays, because other rows point at it.
- **Deleted for good:** projects, recipes, favorites, Existences and the shopping list.

### Profile photo

```sql
-- database/repeatable/StoredProcedures/R__sp_UpdateUserAvatar.sql
CREATE OR ALTER PROCEDURE [dbo].[sp_UpdateUserAvatar] @UserId NVARCHAR(450), @AvatarPath NVARCHAR(200)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [AvatarPath] = @AvatarPath, [UpdatedBy] = @UserId, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId AND [IsDeleted] = 0;
END
```

## Catalog: brands, paint reads and import

The app's database role can only `EXECUTE` (see the role at the end of the DDL), so every read needs a procedure too: a plain `SELECT` from a view fails in the deployed app, even though it works locally when connected as `sa`.

```sql
-- database/migrations/V4__seed_brands.sql — reference data, so it ships as a migration
INSERT INTO [dbo].[Brands] ([Name], [Slug]) VALUES
    (N'Vallejo', N'vallejo'),
    (N'AK', N'ak'),
    (N'Monument', N'monument'),
    (N'Citadel', N'citadel'),
    (N'Green Stuff World', N'green-stuff-world');
```

```sql
-- database/repeatable/StoredProcedures/R__sp_ListBrands.sql — the brand pickers and the catalog import
CREATE OR ALTER PROCEDURE [dbo].[sp_ListBrands] @ActiveOnly BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Name], [Slug], [LogoUrl], [IsActive]
    FROM [dbo].[vw_ActiveBrands]
    WHERE @ActiveOnly = 0 OR [IsActive] = 1
    ORDER BY [Name];
END
```

**Brand writes (Admin).** `sp_CreateBrand` and `sp_UpdateBrand` return an outcome (`Ok`, `NotFound`, `NameTaken`, `SlugTaken`; name and slug are unique ignoring case, as the constraints are under the database collation) and the brand id. `sp_UpdateBrand` also returns, only when the name changed, the ids of the brand's active paints, because each paint's search document carries the brand name. `sp_SetBrandLogo` stores the address of an uploaded logo, and `sp_GetBrandById` reads one brand for the Admin form (retired ones included). See [../workflows/admin.md](../workflows/admin.md#brands-and-logos).

```sql
-- database/repeatable/StoredProcedures/R__sp_GetPaintById.sql — paint detail
CREATE OR ALTER PROCEDURE [dbo].[sp_GetPaintById] @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE p.[Id] = @PaintId;
END
```

```sql
-- database/repeatable/StoredProcedures/R__sp_ListPaints.sql
-- The catalog list behind Explore. First result: one page of paints. Second result: how many pass the filters.
-- @Sort: 0 brand, then the brand's own order, 1 name, 2 brand, then brand code, 3 color (by family, then light to dark).
-- With @UserId, each paint says whether the user favorited it and owns it, and @Owned / @Favorite (1 = only those,
-- 0 = only the others) filter on that. Without it, both flags are NULL and the result is the same for everyone.
-- No OPTION (RECOMPILE): at catalog size it cost about 10 ms per call in compiling and bought nothing; see
-- docs/database/schema.md ("Explore: one filter function, three lists") for the measurements and when to revisit.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaints] @Skip INT = 0, @Take INT = 500, @Brand NVARCHAR(200) = NULL,
    @Category NVARCHAR(64) = NULL, @BrandId INT = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Sort TINYINT = 0,
    @UserId NVARCHAR(450) = NULL, @Owned BIT = NULL, @Favorite BIT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT x.[Id], x.[BrandId], x.[Brand], x.[Name], x.[NameEs], x.[BrandCode], x.[Category], x.[Finish], x.[ColorFamily],
           x.[HexCode], x.[RgbR], x.[RgbG], x.[RgbB], x.[ReleasedYear], x.[IsDiscontinued],
           CASE WHEN @UserId IS NULL THEN NULL WHEN f.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [IsFavorite],
           CASE WHEN @UserId IS NULL THEN NULL WHEN i.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [InExistences]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[Id]
    WHERE (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @Sort = 1 THEN x.[Name] END,
        CASE WHEN @Sort = 2 THEN x.[Brand] END,
        CASE WHEN @Sort = 2 THEN x.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 3 THEN CASE x.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 THEN x.[LabL] END DESC,
        x.[Brand], ISNULL(x.[Position], 2147483647), x.[BrandCodeNormalized], x.[Name], x.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[Id]
    WHERE (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL));
END
```

```sql
-- database/repeatable/StoredProcedures/R__sp_UpsertPaint.sql — catalog import; returns the paint's Id.
-- Matches on brand + normalized brand code when there is a code, else brand + category + name.
-- A line without a category only matches paints without one. A line without a color leaves a stored color alone.
-- One line describes at most one bottle (@VolumeMl, @PackageCode, @Barcode). It updates the paint's bottle with that
-- barcode, else with that size, else the one of unknown size, and adds one when none fits; the paint's other bottles
-- stay. @BarcodeDerived = 1 marks a barcode the import computed: it only fills a bottle that has none, and is dropped
-- when another paint already has it. A blank value never erases a stored one.
CREATE OR ALTER PROCEDURE [dbo].[sp_UpsertPaint]
    @BrandId INT,
    @Name NVARCHAR(64),
    @NameEs NVARCHAR(64) = NULL,
    @RgbR SMALLINT = NULL, @RgbG SMALLINT = NULL, @RgbB SMALLINT = NULL,     -- all three, or none for a paint with no color
    @HexCode NVARCHAR(8) = NULL,
    @L DECIMAL(5,2) = NULL, @A DECIMAL(5,2) = NULL, @B DECIMAL(5,2) = NULL,  -- computed from RGB when left out
    @BrandCode NVARCHAR(32) = NULL,
    @VolumeMl DECIMAL(6,1) = NULL,
    @PackageCode NVARCHAR(32) = NULL,
    @Barcode NVARCHAR(14) = NULL,
    @BarcodeDerived BIT = 0,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Id INT;
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    IF @L IS NULL AND @RgbR IS NOT NULL
        SELECT @L = [L], @A = [A], @B = [B] FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB);

    BEGIN TRANSACTION;

    BEGIN TRY
        IF @Code IS NOT NULL
            SELECT @Id = [Id] FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
            WHERE [BrandId] = @BrandId AND [BrandCodeNormalized] = @Code;
        ELSE
            SELECT TOP (1) @Id = [Id] FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
            WHERE [BrandId] = @BrandId AND [Name] = @Name AND ISNULL([Category], N'') = ISNULL(@Category, N'')
            ORDER BY [IsDeleted], [Id];

        IF @Id IS NULL
        BEGIN
            INSERT INTO [dbo].[Paints] ([BrandId], [Name], [NameEs], [RgbR], [RgbG], [RgbB], [LabL], [LabA], [LabB],
                                        [HexCode], [BrandCode], [Category], [Finish], [ReleasedYear])
            VALUES (@BrandId, @Name, @NameEs, @RgbR, @RgbG, @RgbB, @L, @A, @B,
                    @HexCode, @BrandCode, @Category, @Finish, @ReleasedYear);
            SET @Id = SCOPE_IDENTITY();
        END
        ELSE
            -- IsDeleted = 0 restores a removed paint. A blank CSV cell never erases a stored value.
            UPDATE [dbo].[Paints]
            SET [Name] = @Name, [NameEs] = COALESCE(@NameEs, [NameEs]),
                [RgbR] = COALESCE(@RgbR, [RgbR]), [RgbG] = COALESCE(@RgbG, [RgbG]), [RgbB] = COALESCE(@RgbB, [RgbB]),
                [LabL] = COALESCE(@L, [LabL]), [LabA] = COALESCE(@A, [LabA]), [LabB] = COALESCE(@B, [LabB]),
                [HexCode] = COALESCE(@HexCode, [HexCode]),
                [BrandCode] = COALESCE(@BrandCode, [BrandCode]),
                [Category] = COALESCE(@Category, [Category]),
                [Finish] = COALESCE(@Finish, [Finish]),
                [ReleasedYear] = COALESCE(@ReleasedYear, [ReleasedYear]),
                [IsDeleted] = 0, [UpdatedAt] = GETUTCDATE()
            WHERE [Id] = @Id;

        IF @Barcode IS NOT NULL AND @BarcodeDerived = 1
           AND EXISTS (SELECT 1 FROM [dbo].[PaintPackages] WHERE [Barcode] = @Barcode AND [PaintId] <> @Id)
            SET @Barcode = NULL;

        IF @VolumeMl IS NOT NULL OR @PackageCode IS NOT NULL OR @Barcode IS NOT NULL
        BEGIN
            DECLARE @PackageId INT;
            SELECT TOP (1) @PackageId = [Id] FROM [dbo].[PaintPackages] WITH (UPDLOCK, HOLDLOCK)
            WHERE [PaintId] = @Id
              AND ((@Barcode IS NOT NULL AND [Barcode] = @Barcode)
                   OR (@VolumeMl IS NOT NULL AND [VolumeMl] = @VolumeMl)
                   OR (@VolumeMl IS NULL AND [VolumeMl] IS NULL))
            ORDER BY CASE WHEN @Barcode IS NOT NULL AND [Barcode] = @Barcode THEN 0
                          WHEN @VolumeMl IS NOT NULL AND [VolumeMl] = @VolumeMl THEN 1 ELSE 2 END, [Id];

            IF @PackageId IS NULL
                INSERT INTO [dbo].[PaintPackages] ([PaintId], [VolumeMl], [PackageCode], [Barcode], [BarcodeDerived])
                VALUES (@Id, @VolumeMl, @PackageCode, @Barcode, CASE WHEN @Barcode IS NOT NULL THEN @BarcodeDerived ELSE 0 END);
            ELSE
                UPDATE [dbo].[PaintPackages]
                SET [VolumeMl] = COALESCE(@VolumeMl, [VolumeMl]),
                    [PackageCode] = COALESCE(@PackageCode, [PackageCode]),
                    [BarcodeDerived] = CASE WHEN @Barcode IS NULL THEN [BarcodeDerived]
                                            WHEN @BarcodeDerived = 1 THEN CASE WHEN [Barcode] IS NULL THEN 1 ELSE [BarcodeDerived] END
                                            ELSE 0 END,
                    [Barcode] = CASE WHEN @Barcode IS NULL THEN [Barcode]
                                     WHEN @BarcodeDerived = 1 THEN COALESCE([Barcode], @Barcode)
                                     ELSE @Barcode END
                WHERE [Id] = @PackageId;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Id AS [PaintId];
END
```

## Catalog import results

One row per CSV line that has been processed, with the reason when it failed. A retried batch overwrites its own rows, so counts stay right. See [database-seeding.md](../workflows/database-seeding.md).

```sql
-- database/migrations/V5__catalog_import.sql
CREATE TABLE [dbo].[CatalogImports] (
    [Id] INT IDENTITY(1,1) PRIMARY KEY,
    [FileName] NVARCHAR(260) NOT NULL,
    [TotalRows] INT NOT NULL,
    [CreatedBy] NVARCHAR(450) NOT NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    CONSTRAINT [FK_ImportUser] FOREIGN KEY ([CreatedBy]) REFERENCES [Users]([Id])
);

CREATE TABLE [dbo].[CatalogImportRows] (
    [ImportId] INT NOT NULL,
    [RowNumber] INT NOT NULL,               -- line number in the CSV file; the header is line 1
    [BrandName] NVARCHAR(200) NULL,         -- as written in the file
    [PaintName] NVARCHAR(200) NULL,
    [Error] NVARCHAR(500) NULL,             -- NULL = imported
    PRIMARY KEY ([ImportId], [RowNumber]),
    CONSTRAINT [FK_ImportRow] FOREIGN KEY ([ImportId]) REFERENCES [CatalogImports]([Id])
);
```

Cancelling an import (`V13__cancel_catalog_import.sql`) adds `CatalogImports.CancelledAt` and `CancelledBy`, `CatalogImportRows.Cancelled`, and an undo log with one row per imported line: the paint and bottle as they were before it (JSON, NULL when the line created them). The first before-image wins, so a retried line never replaces it.

```sql
CREATE TABLE [dbo].[CatalogImportChanges] (
    [ImportId] INT NOT NULL,
    [RowNumber] INT NOT NULL,
    [PaintId] INT NOT NULL,
    [PaintCreated] BIT NOT NULL,
    [PaintBefore] NVARCHAR(MAX) NULL,       -- JSON of the paint row before the line
    [PackageId] INT NULL,
    [PackageCreated] BIT NOT NULL,
    [PackageBefore] NVARCHAR(MAX) NULL,
    PRIMARY KEY ([ImportId], [RowNumber])
);
```

```sql
-- database/repeatable/StoredProcedures/R__sp_CreateCatalogImport.sql
CREATE OR ALTER PROCEDURE [dbo].[sp_CreateCatalogImport]
    @FileName NVARCHAR(260), @TotalRows INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO [dbo].[CatalogImports] ([FileName], [TotalRows], [CreatedBy]) VALUES (@FileName, @TotalRows, @UserId);
    SELECT CAST(SCOPE_IDENTITY() AS INT) AS [ImportId];
END
```

```sql
-- database/repeatable/StoredProcedures/R__sp_SaveCatalogImportRow.sql — @Error NULL means the row was imported
CREATE OR ALTER PROCEDURE [dbo].[sp_SaveCatalogImportRow]
    @ImportId INT, @RowNumber INT,
    @BrandName NVARCHAR(200) = NULL, @PaintName NVARCHAR(200) = NULL,
    @Error NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[CatalogImportRows]
    SET [BrandName] = @BrandName, [PaintName] = @PaintName, [Error] = @Error
    WHERE [ImportId] = @ImportId AND [RowNumber] = @RowNumber;

    IF @@ROWCOUNT = 0
        INSERT INTO [dbo].[CatalogImportRows] ([ImportId], [RowNumber], [BrandName], [PaintName], [Error])
        VALUES (@ImportId, @RowNumber, @BrandName, @PaintName, @Error);
END
```

```sql
-- database/repeatable/StoredProcedures/R__sp_GetCatalogImport.sql — two result sets: the summary, then the failed rows
CREATE OR ALTER PROCEDURE [dbo].[sp_GetCatalogImport] @ImportId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows],
           COUNT(CASE WHEN r.[RowNumber] IS NOT NULL AND r.[Error] IS NULL THEN 1 END) AS [Succeeded],
           COUNT(CASE WHEN r.[Error] IS NOT NULL THEN 1 END) AS [Failed]
    FROM [dbo].[CatalogImports] i
    LEFT JOIN [dbo].[CatalogImportRows] r ON r.[ImportId] = i.[Id]
    WHERE i.[Id] = @ImportId
    GROUP BY i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows];

    SELECT [RowNumber], [BrandName], [PaintName], [Error]
    FROM [dbo].[CatalogImportRows]
    WHERE [ImportId] = @ImportId AND [Error] IS NOT NULL
    ORDER BY [RowNumber];
END
```

## Pagination: implemented at the database level, the API is a thin passthrough

Every list endpoint (own recipes, favorite paints, Existences, Admin user search, paint search) accepts `skip`/`take` at the API layer (see [../api/api-contract.md](../api/api-contract.md)), but the actual paging work — the part that determines whether this scales — happens inside the stored procedure via `OFFSET`/`FETCH`, backed by an index that already matches the sort order. The API layer never fetches a full result set and slices it in C#:

```sql
-- database/repeatable/StoredProcedures/R__sp_ListUserRecipes.sql
-- First result: one page of the caller's recipes, newest first, with what a list card shows: how many ingredients
-- and their swatch colors in order. Second result: how many recipes there are in total.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListUserRecipes]
    @UserId NVARCHAR(450),
    @Skip INT = 0,
    @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT r.[Id], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt],
           x.[IngredientCount], x.[HexCodes]
    FROM [dbo].[vw_ActiveRecipes] r
    CROSS APPLY (
        -- Reads the Paints base table on purpose, like sp_GetRecipeById: a removed paint stays in its recipes.
        SELECT COUNT(*) AS [IngredientCount],
               STRING_AGG(p.[HexCode], ',') WITHIN GROUP (ORDER BY i.[Order]) AS [HexCodes]
        FROM [dbo].[RecipeIngredients] i
        JOIN [dbo].[Paints] p ON p.[Id] = i.[PaintId]
        WHERE i.[RecipeId] = r.[Id]) x
    WHERE r.[UserId] = @UserId
    ORDER BY r.[CreatedAt] DESC, r.[Id] DESC   -- idx_user_recipes order, with the id breaking ties
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total] FROM [dbo].[vw_ActiveRecipes] WHERE [UserId] = @UserId;
END
```

**Why DB-level `OFFSET`/`FETCH`, not app-level slicing**: the alternative — `SELECT *` into Dapper and taking `.Skip(skip).Take(take)` in C# — pulls the *entire* result across the wire on every page request, which defeats the point of paginating at all once a user's recipe count or the paint catalog grows. `OFFSET`/`FETCH` lets SQL Server stop scanning as soon as it has enough rows, and `idx_user_recipes` (`UserId`, `CreatedAt DESC`) already matches the query's `WHERE` and `ORDER BY`, so this is a cheap, index-ordered read, not a sort-then-skip.

**Why plain offset paging is fine for MVP, not keyset/cursor pagination**: keyset pagination (`WHERE CreatedAt < @lastSeenCreatedAt`) avoids the classic "`OFFSET 100000`" performance cliff on very deep pages, but that cliff only matters at a row count this app doesn't have — one painter's recipes, their favorites and the ~500-paint catalog are all small enough that `OFFSET`/`FETCH` against an already-matching index stays fast at any page depth a real user would ever click to. Revisit only if the catalog size grows by an order of magnitude and `OFFSET`/`FETCH` starts showing up in [database-telemetry.md](../observability/database-telemetry.md)'s regression detection — don't build cursor pagination pre-emptively for volumes that don't exist yet.

**A text search is paged here too**: Meilisearch only names the matching paints (up to 5,000, best first) and SQL Server applies the other filters, the sort and the `OFFSET`/`FETCH` to them, so the paging, the total and the order work as they do for every other list. See [../architecture/search-strategy.md](../architecture/search-strategy.md); the `OFFSET`/`FETCH` pattern above applies to every paginated list in this app (own recipes, favorite paints, Existences, Admin users), which stay on SQL Server.

## Multi-statement consistency: transactional stored procedures

> Every procedure that opens a transaction sets `SET XACT_ABORT ON` first (2026-12-18). Without it, a client timeout while the procedure waits inside its transaction (SQL error -2, which the API and the importer retry) leaves the transaction and its locks open on that connection until the pool resets it. With it, the transaction is rolled back at once. `SchemaTests` checks both the setting and the behaviour.

`CreateRecipe` writes to two tables (`PaintRecipes`, then `RecipeIngredients`) — if that happened as two separate Dapper calls from the handler, a failure between them leaves an orphaned recipe with no ingredients. Rather than managing an `IDbTransaction` across multiple round-trips in C#, the two inserts happen inside **one stored procedure**, wrapped in a single T-SQL transaction, using a **table-valued parameter** to pass the whole ingredient list in one call:

```sql
-- database/migrations/V3__add_recipe_ingredient_type.sql
CREATE TYPE [dbo].[RecipeIngredientTableType] AS TABLE (
    [PaintId] INT NOT NULL,
    [Ratio] DECIMAL(3,2) NOT NULL,
    [Order] SMALLINT NOT NULL
);
```

```sql
-- database/repeatable/StoredProcedures/R__sp_CreatePaintRecipe.sql
CREATE OR ALTER PROCEDURE [dbo].[sp_CreatePaintRecipe]
    @UserId NVARCHAR(450),
    @Name NVARCHAR(MAX),          -- MAX so a value over the column size fails instead of being cut
    @Description NVARCHAR(MAX) = NULL,
    @Ingredients [dbo].[RecipeIngredientTableType] READONLY,
    @RecipeId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;

    BEGIN TRY
        INSERT INTO [dbo].[PaintRecipes] ([UserId], [Name], [Description])
        VALUES (@UserId, @Name, @Description);

        SET @RecipeId = SCOPE_IDENTITY();

        INSERT INTO [dbo].[RecipeIngredients] ([RecipeId], [PaintId], [Ratio], [Order])
        SELECT @RecipeId, [PaintId], [Ratio], [Order] FROM @Ingredients;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
```

`sp_UpdateRecipe` follows the same shape (update the recipe row, delete and re-insert its ingredient rows from the TVP, one transaction), and so does `sp_EraseUser` (anonymize the user, delete everything they made or listed).

This is the general pattern for any future multi-table write, not a one-off for recipes: push the transaction into the stored procedure via a TVP rather than opening `IDbConnection`/`IDbTransaction` in the handler. It fits the project's stored-procedure-first design (all writes already go through a proc), keeps the atomic unit where the database can guarantee it (`ROLLBACK` is unconditional on any error inside the `TRY` block), and avoids a whole class of C#-side transaction-lifetime bugs (forgetting to pass the same `IDbTransaction` to a second `Execute` call, disposing the connection before commit, etc.). Reserve a C#-side `IDbTransaction` for the rare case where the statements genuinely can't be expressed as one stored procedure call — nothing in the current schema needs that.

Dapper passes the TVP as a `DataTable` via `SqlMapper`'s `AsTableValuedParameter()` — see the updated `CreateRecipeHandler` in ["Example: a complete slice" in backend-architecture.md](../architecture/backend-architecture.md#example-a-complete-slice--featuresrecipescreaterecipecs) for the C# side.
