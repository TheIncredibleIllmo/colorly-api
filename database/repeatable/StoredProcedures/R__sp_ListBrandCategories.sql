-- The categories (ranges) a brand's paints are in, for the category filter and the paint form's suggestions.
-- Only paints still in the catalog count; paints without a category are left out.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListBrandCategories] @BrandId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT DISTINCT p.[Category]
    FROM [dbo].[vw_ActivePaints] p
    WHERE p.[BrandId] = @BrandId AND p.[Category] IS NOT NULL
    ORDER BY p.[Category];
END
