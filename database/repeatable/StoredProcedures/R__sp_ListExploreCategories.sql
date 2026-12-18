-- A brand's categories with each one's paint count and up to five colors to preview it: the second level of Explore.
-- Paints without a category are left out. An unknown brand has no rows; the API checks the brand itself.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListExploreCategories] @BrandId INT
AS
BEGIN
    SET NOCOUNT ON;
    WITH ranked AS (
        SELECT p.[Category], p.[HexCode],
               ROW_NUMBER() OVER (PARTITION BY p.[Category]
                                  ORDER BY ISNULL(p.[Position], 2147483647), p.[BrandCodeNormalized], p.[Name], p.[Id]) AS [Rank]
        FROM [dbo].[vw_ActivePaints] p
        WHERE p.[BrandId] = @BrandId AND p.[Category] IS NOT NULL)
    SELECT [Category] AS [Name], COUNT(*) AS [PaintCount],
           STRING_AGG(CASE WHEN [Rank] <= 5 THEN [HexCode] END, N',') WITHIN GROUP (ORDER BY [Rank]) AS [SampleHexCodes]
    FROM ranked
    GROUP BY [Category]
    ORDER BY [Category];
END
