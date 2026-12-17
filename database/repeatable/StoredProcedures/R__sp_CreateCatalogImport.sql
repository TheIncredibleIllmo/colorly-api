CREATE OR ALTER PROCEDURE [dbo].[sp_CreateCatalogImport]
    @FileName NVARCHAR(260), @TotalRows INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO [dbo].[CatalogImports] ([FileName], [TotalRows], [CreatedBy]) VALUES (@FileName, @TotalRows, @UserId);
    SELECT CAST(SCOPE_IDENTITY() AS INT) AS [ImportId];
END
