-- The newest imports first, with the same counts as sp_GetCatalogImport (no failed rows: those come with one import).
-- @Skip pages back to older imports. UploadedByEmail: see sp_GetCatalogImport.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListCatalogImports] @Take INT, @Skip INT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows], i.[CancelledAt],
           CASE WHEN u.[ErasedAt] IS NULL THEN u.[Email] END AS [UploadedByEmail],
           COUNT(CASE WHEN r.[RowNumber] IS NOT NULL AND r.[Error] IS NULL AND r.[Cancelled] = 0 THEN 1 END) AS [Succeeded],
           COUNT(CASE WHEN r.[Error] IS NOT NULL AND r.[Cancelled] = 0 THEN 1 END) AS [Failed],
           COUNT(CASE WHEN r.[Cancelled] = 1 THEN 1 END) AS [CancelledRows]
    FROM [dbo].[CatalogImports] i
    LEFT JOIN [dbo].[CatalogImportRows] r ON r.[ImportId] = i.[Id]
    LEFT JOIN [dbo].[Users] u ON u.[Id] = i.[CreatedBy]
    GROUP BY i.[Id], i.[FileName], i.[CreatedAt], i.[TotalRows], i.[CancelledAt], u.[Email], u.[ErasedAt]
    ORDER BY i.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END
