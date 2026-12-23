-- How many imports sp_ListCatalogImports can page through, so the Admin list can show "Page 1 of N".
CREATE OR ALTER PROCEDURE [dbo].[sp_CountCatalogImports]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*) FROM [dbo].[CatalogImports];
END
