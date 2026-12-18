-- Succeeded and Failed leave out the rows a cancel skipped or undid; those are CancelledRows.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetCatalogImport] @ImportId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows], i.[CancelledAt],
           COUNT(CASE WHEN r.[RowNumber] IS NOT NULL AND r.[Error] IS NULL AND r.[Cancelled] = 0 THEN 1 END) AS [Succeeded],
           COUNT(CASE WHEN r.[Error] IS NOT NULL AND r.[Cancelled] = 0 THEN 1 END) AS [Failed],
           COUNT(CASE WHEN r.[Cancelled] = 1 THEN 1 END) AS [CancelledRows]
    FROM [dbo].[CatalogImports] i
    LEFT JOIN [dbo].[CatalogImportRows] r ON r.[ImportId] = i.[Id]
    WHERE i.[Id] = @ImportId
    GROUP BY i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows], i.[CancelledAt];

    SELECT [RowNumber], [BrandName], [PaintName], [Error]
    FROM [dbo].[CatalogImportRows]
    WHERE [ImportId] = @ImportId AND [Error] IS NOT NULL AND [Cancelled] = 0
    ORDER BY [RowNumber];
END
