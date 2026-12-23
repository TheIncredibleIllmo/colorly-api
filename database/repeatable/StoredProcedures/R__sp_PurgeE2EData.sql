-- Removes what the Playwright browser tests (colorly-e2e) leave in the database: their users, brands, paints,
-- imports, and recipes, with everything pointing at them. Real catalog and user data is never touched.
-- Mirrors scripts/purge-e2e-data.sh so remote dev environments can be cleaned through POST /api/v1/admin/e2e/purge.
CREATE OR ALTER PROCEDURE [dbo].[sp_PurgeE2EData]
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    CREATE TABLE #Users ([Id] NVARCHAR(450) PRIMARY KEY);
    INSERT INTO #Users ([Id])
    SELECT [Id]
    FROM [dbo].[Users]
    WHERE [Id] LIKE N'e2e-%' OR [Id] LIKE N'painter-%' OR [Id] LIKE N'other-%';

    CREATE TABLE #Brands ([Id] INT PRIMARY KEY);
    INSERT INTO #Brands ([Id])
    SELECT [Id]
    FROM [dbo].[Brands]
    WHERE [Name] LIKE N'E2E Brand %';

    CREATE TABLE #Paints ([Id] INT PRIMARY KEY);
    INSERT INTO #Paints ([Id])
    SELECT [Id]
    FROM [dbo].[Paints]
    WHERE [BrandCode] LIKE N'E2E%-%'
       OR [Category] LIKE N'E2E %'
       OR [Name] LIKE N'Bottles Paint %'
       OR [CreatedBy] IN (SELECT [Id] FROM #Users)
       OR [BrandId] IN (SELECT [Id] FROM #Brands);

    CREATE TABLE #Imports ([Id] INT PRIMARY KEY);
    INSERT INTO #Imports ([Id])
    SELECT [Id]
    FROM [dbo].[CatalogImports]
    WHERE [FileName] LIKE N'paints-E2EI-%'
       OR [CreatedBy] IN (SELECT [Id] FROM #Users);

    CREATE TABLE #Recipes ([Id] INT PRIMARY KEY);
    INSERT INTO #Recipes ([Id])
    SELECT [Id]
    FROM [dbo].[PaintRecipes]
    WHERE [UserId] IN (SELECT [Id] FROM #Users);

    BEGIN TRANSACTION;
    DELETE FROM [dbo].[RecipeIngredients] WHERE [RecipeId] IN (SELECT [Id] FROM #Recipes) OR [PaintId] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[PaintRecipes] WHERE [Id] IN (SELECT [Id] FROM #Recipes);
    DELETE FROM [dbo].[UserFavorites] WHERE [UserId] IN (SELECT [Id] FROM #Users) OR [PaintId] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[UserPaintInventory] WHERE [UserId] IN (SELECT [Id] FROM #Users) OR [PaintId] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[PaintEquivalencies] WHERE [SourcePaintId] IN (SELECT [Id] FROM #Paints) OR [EquivalentPaintId] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[CatalogImportChanges] WHERE [ImportId] IN (SELECT [Id] FROM #Imports) OR [PaintId] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[CatalogImportRows] WHERE [ImportId] IN (SELECT [Id] FROM #Imports);
    DELETE FROM [dbo].[CatalogImports] WHERE [Id] IN (SELECT [Id] FROM #Imports);
    DELETE FROM [dbo].[PaintPackages] WHERE [PaintId] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[Paints] WHERE [Id] IN (SELECT [Id] FROM #Paints);
    DELETE FROM [dbo].[Brands] WHERE [Id] IN (SELECT [Id] FROM #Brands);
    DELETE FROM [dbo].[AdminAuditLog] WHERE [UserId] IN (SELECT [Id] FROM #Users);
    DELETE FROM [dbo].[Users] WHERE [Id] IN (SELECT [Id] FROM #Users);
    COMMIT TRANSACTION;

    SELECT
        (SELECT COUNT(*) FROM #Users) AS [Users],
        (SELECT COUNT(*) FROM #Brands) AS [Brands],
        (SELECT COUNT(*) FROM #Paints) AS [Paints],
        (SELECT COUNT(*) FROM #Imports) AS [Imports],
        (SELECT COUNT(*) FROM #Recipes) AS [Recipes];
END
