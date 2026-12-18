-- The catalog list behind Explore. First result: one page of paints. Second result: how many pass the filters.
-- @Sort: 0 brand, then the brand's own order, 1 name, 2 brand, then brand code, 3 color (by family, then light to dark).
-- With @UserId, each paint says whether the user favorited it and owns it, and @Owned / @Favorite (1 = only those,
-- 0 = only the others) filter on that. Without it, both flags are NULL and the result is the same for everyone.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaints] @Skip INT = 0, @Take INT = 500, @Brand NVARCHAR(200) = NULL,
    @Category NVARCHAR(64) = NULL, @BrandId INT = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Sort TINYINT = 0,
    @UserId NVARCHAR(450) = NULL, @Owned BIT = NULL, @Favorite BIT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.*, b.[Name] AS [Brand],
           CASE WHEN @UserId IS NULL THEN NULL WHEN f.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [IsFavorite],
           CASE WHEN @UserId IS NULL THEN NULL WHEN i.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [InExistences]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = x.[Id]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = p.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = p.[Id]
    WHERE (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @Sort = 1 THEN p.[Name] END,
        CASE WHEN @Sort = 2 THEN b.[Name] END,
        CASE WHEN @Sort = 2 THEN p.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 3 THEN CASE p.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 THEN p.[LabL] END DESC,
        b.[Name], ISNULL(p.[Position], 2147483647), p.[BrandCodeNormalized], p.[Name], p.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
    OPTION (RECOMPILE);

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[Id]
    WHERE (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    OPTION (RECOMPILE);
END
