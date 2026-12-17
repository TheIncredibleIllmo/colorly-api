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
    [PreferredLocale] NVARCHAR(8) NOT NULL DEFAULT 'en',  -- 'en' | 'es' — see docs/frontend/i18n/localization-strategy.md
    [AvatarPath] NVARCHAR(200) NULL,  -- Blob key prefix, e.g. 'avatars/{Id}/{uploadId}' — '-sm.webp'/'-md.webp' size variants derived by suffix, not separate columns; see docs/architecture/user-avatar-storage.md
    [CreatedBy] NVARCHAR(450) NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    [UpdatedBy] NVARCHAR(450) NULL,
    [UpdatedAt] DATETIME NULL,
    [IsDeleted] BIT NOT NULL DEFAULT 0,      -- account suspension (Admin) or GDPR erasure — see "Soft-delete audit" below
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
    [Barcode] NVARCHAR(14) NULL,         -- retail barcode, normalized to EAN-13 (or EAN-8) by the API before it's stored or looked up
    [Name] NVARCHAR(64) NOT NULL,
    [Finish] NVARCHAR(64) NULL,
    [RgbR] SMALLINT NOT NULL,
    [RgbG] SMALLINT NOT NULL,
    [RgbB] SMALLINT NOT NULL,
    [LabL] DECIMAL(5,2) NOT NULL,
    [LabA] DECIMAL(5,2) NOT NULL,
    [LabB] DECIMAL(5,2) NOT NULL,
    [HexCode] NVARCHAR(8) NOT NULL,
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
    -- No FULLTEXT INDEX here anymore — paint text search moved to Meilisearch entirely
    -- (see docs/architecture/search-strategy.md); SQL Server no longer serves any text-search query.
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
    [Name] NVARCHAR(64) NOT NULL,
    [Description] NVARCHAR(512) NULL,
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

-- Existences: the paints a user owns — see "Existences" below and docs/architecture/existences.md
CREATE TABLE [dbo].[UserPaintInventory] (
    [UserId] NVARCHAR(450) NOT NULL,
    [PaintId] INT NOT NULL,
    [AddedAt] DATETIME DEFAULT GETUTCDATE(),
    PRIMARY KEY ([UserId], [PaintId]),         -- one row per owned paint; also serves "list my Existences"
    CONSTRAINT [FK_InventoryUser] FOREIGN KEY ([UserId]) REFERENCES [Users]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_InventoryPaint] FOREIGN KEY ([PaintId]) REFERENCES [Paints]([Id])
);

-- A barcode or a brand code identifies at most one paint. Filtered, so paints without one don't collide.
-- (Filtered-index predicates can't reference computed columns, hence BrandCode IS NOT NULL.)
CREATE UNIQUE INDEX [ux_paint_barcode] ON [dbo].[Paints] ([Barcode]) WHERE [Barcode] IS NOT NULL;
CREATE UNIQUE INDEX [ux_paint_brand_code] ON [dbo].[Paints] ([BrandId], [BrandCodeNormalized]) WHERE [BrandCode] IS NOT NULL;

-- Spatial-locality index for ΔE nearest-neighbor lookups — see docs/observability/database-telemetry.md
CREATE CLUSTERED INDEX [idx_lab_space]
ON [dbo].[Paints] ([LabL], [LabA], [LabB]);

-- Least-privilege role for the app's own Managed Identity connection — EXECUTE only,
-- no table grants; see docs/infrastructure/terraform-strategy.md for how the App
-- Service's identity gets added as a member of this role post-deploy.
CREATE ROLE [db_executor];
GRANT EXECUTE ON SCHEMA::[dbo] TO [db_executor];
