-- One active brand (first result, no row if there is none) and its categories (second result), with each category's
-- paint count and up to five colors to preview it: the second level of Explore. Paints without a category are only
-- in the brand's own count.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListExploreCategories] @BrandId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT b.[Id], b.[Name], b.[Slug], b.[LogoUrl],
           (SELECT COUNT(*) FROM [dbo].[vw_ActivePaints] p WHERE p.[BrandId] = b.[Id]) AS [PaintCount],
           (SELECT COUNT(DISTINCT p.[Category]) FROM [dbo].[vw_ActivePaints] p WHERE p.[BrandId] = b.[Id]) AS [CategoryCount]
    FROM [dbo].[vw_ActiveBrands] b
    WHERE b.[Id] = @BrandId AND b.[IsActive] = 1;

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
