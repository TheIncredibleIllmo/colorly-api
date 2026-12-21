-- First result: one page of favorites, newest first unless @Sort says otherwise. Second result: how many pass the filters.
-- Filters as in fn_FilteredPaints, plus @Owned (1 = only paints in the user's Existences, 0 = only the others).
-- @UseMatches = 1: only the paints in @Matches (the text search's answer; @Q is then NULL), best match first when @Sort = 0.
-- @Sort: 0 newest saved, 1 name, 2 brand code, 3 color (by family, then light to dark), 4 newest saved (the same as 0, but
-- a text search does not put the best match first).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListFavoritePaints] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 20,
    @BrandId INT = NULL, @Category NVARCHAR(64) = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Owned BIT = NULL, @Sort TINYINT = 0,
    @UseMatches BIT = 0, @Matches [dbo].[PaintMatchTableType] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SELECT x.[Id], x.[BrandId], x.[Brand], x.[Name], x.[NameEs], x.[BrandCode], x.[Category], x.[Finish], x.[ColorFamily],
           x.[HexCode], x.[RgbR], x.[RgbG], x.[RgbB], x.[ReleasedYear], x.[IsDiscontinued], f.[SavedAt],
           CAST(1 AS BIT) AS [IsFavorite],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = f.[PaintId]
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = f.[UserId] AND i.[PaintId] = f.[PaintId]
    WHERE f.[UserId] = @UserId AND (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @UseMatches = 1 AND @Sort = 0 THEN m.[Rank] END,
        CASE WHEN @Sort = 1 THEN x.[Name] END,
        CASE WHEN @Sort = 2 THEN x.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 3 THEN CASE x.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 THEN x.[LabL] END DESC,
        CASE WHEN @Sort = 7 THEN x.[Category] END,
        CASE WHEN @Sort = 7 THEN x.[BrandCodeNormalized] END,
        CASE WHEN @Sort IN (0, 4) THEN f.[SavedAt] END DESC,
        x.[Name], x.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = f.[PaintId]
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = f.[UserId] AND i.[PaintId] = f.[PaintId]
    WHERE f.[UserId] = @UserId AND (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Owned IS NULL OR (@Owned = 1 AND i.[PaintId] IS NOT NULL) OR (@Owned = 0 AND i.[PaintId] IS NULL));
END
