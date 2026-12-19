-- The active paints that pass the filters Explore, Favorites and Existences share, with every column those lists show
-- and sort by, so a caller reads each paint once and never joins back to Paints. A NULL filter is off.
--   @Brand is a brand name, @Q matches part of a name or of a brand code ("70.951" and "70951" both find it),
--   @Discontinued 1 = only discontinued, 0 = only paints still sold, @ColorFamily N'None' = only paints with no color.
-- Reads the tables, not vw_ActivePaints: functions are created before views (see migration-strategy.md), so the
-- soft-delete rule of the two views is repeated here. The column list is explicit, so a column added to Paints
-- later does not reach the lists by accident; add it here when a list needs it.
CREATE OR ALTER FUNCTION [dbo].[fn_FilteredPaints](
    @BrandId INT, @Brand NVARCHAR(200), @Category NVARCHAR(64), @Q NVARCHAR(64), @Finish NVARCHAR(64),
    @ColorFamily NVARCHAR(16), @Discontinued BIT)
RETURNS TABLE
AS RETURN
(
    SELECT p.[Id], p.[BrandId], b.[Name] AS [Brand], p.[Name], p.[NameEs], p.[BrandCode], p.[BrandCodeNormalized],
           p.[Category], p.[Finish], p.[ColorFamily], p.[HexCode], p.[RgbR], p.[RgbG], p.[RgbB], p.[ReleasedYear],
           p.[IsDiscontinued], p.[Position], p.[LabL], p.[CreatedAt]
    FROM [dbo].[Paints] p
    JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    WHERE p.[IsDeleted] = 0 AND b.[IsDeleted] = 0
      AND (@BrandId IS NULL OR p.[BrandId] = @BrandId)
      AND (@Brand IS NULL OR b.[Name] = @Brand)
      AND (@Category IS NULL OR p.[Category] = @Category)
      AND (@Finish IS NULL OR p.[Finish] = @Finish)
      AND (@ColorFamily IS NULL OR p.[ColorFamily] = @ColorFamily OR (@ColorFamily = N'None' AND p.[ColorFamily] IS NULL))
      AND (@Discontinued IS NULL OR p.[IsDiscontinued] = @Discontinued)
      AND (@Q IS NULL
           OR p.[Name] LIKE N'%' + REPLACE(REPLACE(REPLACE(REPLACE(@Q, N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%' ESCAPE N'\'
           OR p.[BrandCode] LIKE N'%' + REPLACE(REPLACE(REPLACE(REPLACE(@Q, N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%' ESCAPE N'\'
           OR (REPLACE(REPLACE(REPLACE(@Q, N' ', N''), N'.', N''), N'-', N'') <> N''
               AND p.[BrandCodeNormalized] LIKE N'%' + REPLACE(REPLACE(REPLACE(REPLACE(UPPER(REPLACE(REPLACE(REPLACE(@Q, N' ', N''), N'.', N''), N'-', N'')), N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%' ESCAPE N'\'))
)
