CREATE OR ALTER PROCEDURE [dbo].[sp_ListBrands] @ActiveOnly BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Name], [Slug], [LogoUrl], [IsActive]
    FROM [dbo].[vw_ActiveBrands]
    WHERE @ActiveOnly = 0 OR [IsActive] = 1
    ORDER BY [Name];
END
