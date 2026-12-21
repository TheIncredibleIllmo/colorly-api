-- The catalog list behind Explore. First result: one page of paints. Second result: how many pass the filters.
-- @Sort: 0 brand, then the brand's own order, 1 name, 2 brand, then brand code, 3 color (by family, then light to dark),
-- 4 newest first (when the paint was added to the catalog), 5 barcode (the first bottle's), 6 brand name, 7 category (then the brand's own order).
-- @Reverse = 1 turns the chosen order round (Admin's sortable columns); it does nothing for @Sort = 0.
-- With @UserId, each paint says whether the user favorited it and owns it, and @Owned / @Favorite (1 = only those,
-- 0 = only the others) filter on that. Without it, both flags are NULL and the result is the same for everyone.
-- @UseMatches = 1: only the paints in @Matches (the text search's answer, see sp_ListPaintSearchDocuments), and with @Sort = 0
-- the best match comes first. The caller then leaves @Q NULL; @Q is the plain LIKE the API falls back to when the
-- search engine is down or finds nothing.
-- No OPTION (RECOMPILE): at catalog size it cost about 10 ms per call in compiling and bought nothing; see
-- docs/database/schema.md ("Explore: one filter function, three lists") for the measurements and when to revisit.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaints] @Skip INT = 0, @Take INT = 500, @Brand NVARCHAR(200) = NULL,
    @Category NVARCHAR(64) = NULL, @BrandId INT = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Sort TINYINT = 0,
    @UserId NVARCHAR(450) = NULL, @Owned BIT = NULL, @Favorite BIT = NULL,
    @UseMatches BIT = 0, @Matches [dbo].[PaintMatchTableType] READONLY, @Reverse BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    SELECT x.[Id], x.[BrandId], x.[Brand], x.[Name], x.[NameEs], x.[BrandCode], x.[Category], x.[Finish], x.[ColorFamily],
           x.[HexCode], x.[RgbR], x.[RgbG], x.[RgbB], x.[ReleasedYear], x.[IsDiscontinued],
           TODATETIMEOFFSET(x.[CreatedAt], 0) AS [CreatedAt], -- stored as UTC
           bc.[Barcode],
           CASE WHEN @UserId IS NULL THEN NULL WHEN f.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [IsFavorite],
           CASE WHEN @UserId IS NULL THEN NULL WHEN i.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [InExistences]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[Id]
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    OUTER APPLY (SELECT TOP (1) pk.[Barcode] FROM [dbo].[PaintPackages] pk
                 WHERE pk.[PaintId] = x.[Id] AND pk.[Barcode] IS NOT NULL ORDER BY pk.[Id]) bc
    WHERE (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @UseMatches = 1 AND @Sort = 0 THEN m.[Rank] END,
        CASE WHEN @Sort = 1 AND @Reverse = 0 THEN x.[Name] END,
        CASE WHEN @Sort = 1 AND @Reverse = 1 THEN x.[Name] END DESC,
        CASE WHEN @Sort = 2 AND @Reverse = 0 THEN x.[Brand] END,
        CASE WHEN @Sort = 2 AND @Reverse = 0 THEN x.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 2 AND @Reverse = 1 THEN x.[Brand] END DESC,
        CASE WHEN @Sort = 2 AND @Reverse = 1 THEN x.[BrandCodeNormalized] END DESC,
        CASE WHEN @Sort = 3 AND @Reverse = 0 THEN CASE x.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 AND @Reverse = 0 THEN x.[LabL] END DESC,
        CASE WHEN @Sort = 3 AND @Reverse = 1 THEN CASE x.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END DESC,
        CASE WHEN @Sort = 3 AND @Reverse = 1 THEN x.[LabL] END,
        CASE WHEN @Sort = 4 AND @Reverse = 0 THEN x.[CreatedAt] END DESC,
        CASE WHEN @Sort = 4 AND @Reverse = 1 THEN x.[CreatedAt] END,
        CASE WHEN @Sort = 5 AND @Reverse = 0 THEN bc.[Barcode] END,
        CASE WHEN @Sort = 5 AND @Reverse = 1 THEN bc.[Barcode] END DESC,
        CASE WHEN @Sort = 6 AND @Reverse = 0 THEN x.[Brand] END,
        CASE WHEN @Sort = 6 AND @Reverse = 1 THEN x.[Brand] END DESC,
        CASE WHEN @Sort = 7 AND @Reverse = 0 THEN x.[Category] END,
        CASE WHEN @Sort = 7 AND @Reverse = 1 THEN x.[Category] END DESC,
        x.[Brand], ISNULL(x.[Position], 2147483647), x.[BrandCodeNormalized], x.[Name], x.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[Id]
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    WHERE (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL));
END
