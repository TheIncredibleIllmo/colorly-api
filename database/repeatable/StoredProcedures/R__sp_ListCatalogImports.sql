-- The newest imports first, with the same counts as sp_GetCatalogImport (no failed rows: those come with one import).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListCatalogImports] @Take INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (@Take) i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows], i.[CancelledAt],
           COUNT(CASE WHEN r.[RowNumber] IS NOT NULL AND r.[Error] IS NULL AND r.[Cancelled] = 0 THEN 1 END) AS [Succeeded],
           COUNT(CASE WHEN r.[Error] IS NOT NULL AND r.[Cancelled] = 0 THEN 1 END) AS [Failed],
           COUNT(CASE WHEN r.[Cancelled] = 1 THEN 1 END) AS [CancelledRows]
    FROM [dbo].[CatalogImports] i
    LEFT JOIN [dbo].[CatalogImportRows] r ON r.[ImportId] = i.[Id]
    GROUP BY i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows], i.[CancelledAt]
    ORDER BY i.[Id] DESC;
END
