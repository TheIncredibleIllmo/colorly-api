-- Cancels a catalog import and undoes what it already did, in one transaction.
--   * The update of the import row waits for the rows being imported right now (sp_UpsertPaint holds a shared lock on it),
--     and every row after it is skipped, so nothing is imported behind the undo.
--   * A paint the import created is deleted, or only marked IsDeleted when a user already saved it in favorites,
--     Existences, a shopping list, a recipe or a project. A paint or bottle it updated goes back to the values it had before the import.
--   * Edits made to those paints by hand while the import ran are overwritten by the old values.
-- Answers twice, so a second cancel is harmless: first {Found, AlreadyCancelled, RolledBackRows}, then the ids of the
-- paints that changed (for the search index).
CREATE OR ALTER PROCEDURE [dbo].[sp_CancelCatalogImport] @ImportId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    UPDATE [dbo].[CatalogImports] SET [CancelledAt] = GETUTCDATE(), [CancelledBy] = @UserId
    WHERE [Id] = @ImportId AND [CancelledAt] IS NULL;

    IF @@ROWCOUNT = 0
    BEGIN
        COMMIT TRANSACTION;
        SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM [dbo].[CatalogImports] WHERE [Id] = @ImportId) THEN 1 ELSE 0 END AS BIT) AS [Found],
               CAST(1 AS BIT) AS [AlreadyCancelled],
               (SELECT COUNT(*) FROM [dbo].[CatalogImportRows] WHERE [ImportId] = @ImportId AND [Cancelled] = 1) AS [RolledBackRows];
        SELECT CAST(NULL AS INT) AS [PaintId] WHERE 1 = 0;
        RETURN;
    END

    SELECT [RowNumber], [PaintId], [PaintCreated], [PaintBefore], [PackageId], [PackageCreated], [PackageBefore]
    INTO #Changes FROM [dbo].[CatalogImportChanges] WHERE [ImportId] = @ImportId;

    SELECT DISTINCT [PaintId] INTO #Affected FROM #Changes;
    SELECT DISTINCT [PaintId] INTO #Created FROM #Changes WHERE [PaintCreated] = 1;

    -- Barcodes and bottles the import added
    DELETE FROM [dbo].[PaintOtherBarcodes] WHERE [ImportId] = @ImportId;
    DELETE FROM [dbo].[PaintPackages] WHERE [Id] IN (SELECT [PackageId] FROM #Changes WHERE [PackageCreated] = 1);

    -- Bottles it changed: the first row to touch one holds the original values
    ;WITH [First] AS (
        SELECT [PackageId], [PackageBefore], ROW_NUMBER() OVER (PARTITION BY [PackageId] ORDER BY [RowNumber]) AS [N]
        FROM #Changes WHERE [PackageCreated] = 0 AND [PackageId] IS NOT NULL AND [PackageBefore] IS NOT NULL)
    UPDATE p SET [VolumeMl] = j.[VolumeMl], [PackageCode] = j.[PackageCode], [Barcode] = j.[Barcode], [BarcodeDerived] = j.[BarcodeDerived]
    FROM [dbo].[PaintPackages] p
    JOIN [First] f ON f.[PackageId] = p.[Id] AND f.[N] = 1
    CROSS APPLY OPENJSON(f.[PackageBefore]) WITH (
        [VolumeMl] DECIMAL(6,1) '$.VolumeMl', [PackageCode] NVARCHAR(32) '$.PackageCode',
        [Barcode] NVARCHAR(14) '$.Barcode', [BarcodeDerived] BIT '$.BarcodeDerived') j;

    -- Paints the import created: gone, unless something already points at them
    SELECT c.[PaintId] INTO #Unused FROM #Created c
    WHERE NOT EXISTS (SELECT 1 FROM [dbo].[UserFavorites] WHERE [PaintId] = c.[PaintId])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] WHERE [PaintId] = c.[PaintId])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[RecipeIngredients] WHERE [PaintId] = c.[PaintId])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[ShoppingListItems] WHERE [PaintId] = c.[PaintId])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[ProjectStepPaints] WHERE [PaintId] = c.[PaintId])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[ProjectPhotoColors] WHERE [PaintId] = c.[PaintId])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[PaintEquivalencies] WHERE [SourcePaintId] = c.[PaintId] OR [EquivalentPaintId] = c.[PaintId]);

    DELETE FROM [dbo].[PaintOtherBarcodes] WHERE [PaintId] IN (SELECT [PaintId] FROM #Unused);
    DELETE FROM [dbo].[PaintPackages] WHERE [PaintId] IN (SELECT [PaintId] FROM #Unused);
    DELETE FROM [dbo].[Paints] WHERE [Id] IN (SELECT [PaintId] FROM #Unused);
    UPDATE [dbo].[Paints] SET [IsDeleted] = 1, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] IN (SELECT [PaintId] FROM #Created) AND [Id] NOT IN (SELECT [PaintId] FROM #Unused);

    -- Paints it changed: the first row to touch one holds the original values
    ;WITH [First] AS (
        SELECT [PaintId], [PaintBefore], ROW_NUMBER() OVER (PARTITION BY [PaintId] ORDER BY [RowNumber]) AS [N]
        FROM #Changes WHERE [PaintBefore] IS NOT NULL AND [PaintId] NOT IN (SELECT [PaintId] FROM #Created))
    UPDATE p SET [Name] = j.[Name], [NameEs] = j.[NameEs], [Finish] = j.[Finish],
                 [RgbR] = j.[RgbR], [RgbG] = j.[RgbG], [RgbB] = j.[RgbB], [LabL] = j.[LabL], [LabA] = j.[LabA], [LabB] = j.[LabB],
                 [HexCode] = j.[HexCode], [BrandCode] = j.[BrandCode], [Category] = j.[Category], [ReleasedYear] = j.[ReleasedYear],
                 [IsDeleted] = j.[IsDeleted], [UpdatedAt] = j.[UpdatedAt]
    FROM [dbo].[Paints] p
    JOIN [First] f ON f.[PaintId] = p.[Id] AND f.[N] = 1
    CROSS APPLY OPENJSON(f.[PaintBefore]) WITH (
        [Name] NVARCHAR(64) '$.Name', [NameEs] NVARCHAR(64) '$.NameEs', [Finish] NVARCHAR(64) '$.Finish',
        [RgbR] SMALLINT '$.RgbR', [RgbG] SMALLINT '$.RgbG', [RgbB] SMALLINT '$.RgbB',
        [LabL] DECIMAL(5,2) '$.LabL', [LabA] DECIMAL(5,2) '$.LabA', [LabB] DECIMAL(5,2) '$.LabB',
        [HexCode] NVARCHAR(8) '$.HexCode', [BrandCode] NVARCHAR(32) '$.BrandCode', [Category] NVARCHAR(64) '$.Category',
        [ReleasedYear] SMALLINT '$.ReleasedYear', [IsDeleted] BIT '$.IsDeleted', [UpdatedAt] DATETIME '$.UpdatedAt') j;

    -- Every imported row is now undone
    UPDATE [dbo].[CatalogImportRows] SET [Cancelled] = 1
    WHERE [ImportId] = @ImportId AND [Error] IS NULL AND [Cancelled] = 0;
    DECLARE @RolledBack INT = @@ROWCOUNT;

    COMMIT TRANSACTION;

    SELECT CAST(1 AS BIT) AS [Found], CAST(0 AS BIT) AS [AlreadyCancelled], @RolledBack AS [RolledBackRows];
    SELECT [PaintId] FROM #Affected;
END
