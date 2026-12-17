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
