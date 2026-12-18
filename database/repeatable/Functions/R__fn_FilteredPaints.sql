-- Reads the tables, not vw_ActivePaints: functions are created before views (see migration-strategy.md), so the
-- soft-delete rule of the two views is repeated here.
-- The ids of the active paints that pass the filters Explore, Favorites and Existences share. A NULL filter is off.
--   @Brand is a brand name, @Q matches part of a name or of a brand code ("70.951" and "70951" both find it),
--   @Discontinued 1 = only discontinued, 0 = only paints still sold.
CREATE OR ALTER FUNCTION [dbo].[fn_FilteredPaints](
    @BrandId INT, @Brand NVARCHAR(200), @Category NVARCHAR(64), @Q NVARCHAR(64), @Finish NVARCHAR(64),
    @ColorFamily NVARCHAR(16), @Discontinued BIT)
RETURNS TABLE
AS RETURN
(
    SELECT p.[Id]
    FROM [dbo].[Paints] p
    JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    WHERE p.[IsDeleted] = 0 AND b.[IsDeleted] = 0
      AND (@BrandId IS NULL OR p.[BrandId] = @BrandId)
      AND (@Brand IS NULL OR b.[Name] = @Brand)
      AND (@Category IS NULL OR p.[Category] = @Category)
      AND (@Finish IS NULL OR p.[Finish] = @Finish)
      AND (@ColorFamily IS NULL OR p.[ColorFamily] = @ColorFamily)
      AND (@Discontinued IS NULL OR p.[IsDiscontinued] = @Discontinued)
      AND (@Q IS NULL
           OR p.[Name] LIKE N'%' + REPLACE(REPLACE(REPLACE(REPLACE(@Q, N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%' ESCAPE N'\'
           OR p.[BrandCode] LIKE N'%' + REPLACE(REPLACE(REPLACE(REPLACE(@Q, N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%' ESCAPE N'\'
           OR (REPLACE(REPLACE(REPLACE(@Q, N' ', N''), N'.', N''), N'-', N'') <> N''
               AND p.[BrandCodeNormalized] LIKE N'%' + REPLACE(REPLACE(REPLACE(REPLACE(UPPER(REPLACE(REPLACE(REPLACE(@Q, N' ', N''), N'.', N''), N'-', N'')), N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[') + N'%' ESCAPE N'\'))
)
