-- Every active brand with how many active paints and how many categories it has: the first level of Explore.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListExploreBrands]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT b.[Id], b.[Name], b.[Slug], b.[LogoUrl],
           COUNT(p.[Id]) AS [PaintCount], COUNT(DISTINCT p.[Category]) AS [CategoryCount]
    FROM [dbo].[vw_ActiveBrands] b
    LEFT JOIN [dbo].[vw_ActivePaints] p ON p.[BrandId] = b.[Id]
    WHERE b.[IsActive] = 1
    GROUP BY b.[Id], b.[Name], b.[Slug], b.[LogoUrl]
    ORDER BY b.[Name];
END
