-- First result: one page of Existences, newest first unless @Sort says otherwise. Second result: how many pass the filters.
-- Filters as in fn_FilteredPaints, plus @Favorite (1 = only favorites, 0 = only the others).
-- @Sort: 0 newest added, 1 name, 2 brand code, 3 color (by family, then light to dark).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListInventory] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 50,
    @BrandId INT = NULL, @Category NVARCHAR(64) = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Favorite BIT = NULL, @Sort TINYINT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.[Id] AS [PaintId], p.[Name], p.[HexCode], p.[BrandCode], p.[Category], p.[Finish], p.[ColorFamily],
           p.[IsDiscontinued], b.[Name] AS [Brand], i.[AddedAt],
           CAST(CASE WHEN f.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsFavorite]
    FROM [dbo].[UserPaintInventory] i
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = i.[PaintId]
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = i.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = i.[UserId] AND f.[PaintId] = i.[PaintId]
    WHERE i.[UserId] = @UserId
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    ORDER BY
        CASE WHEN @Sort = 1 THEN p.[Name] END,
        CASE WHEN @Sort = 2 THEN p.[BrandCodeNormalized] END,
        CASE WHEN @Sort = 3 THEN CASE p.[ColorFamily]
            WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
            WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
            ELSE 11 END END,
        CASE WHEN @Sort = 3 THEN p.[LabL] END DESC,
        CASE WHEN @Sort = 0 THEN i.[AddedAt] END DESC,
        p.[Name], p.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
    OPTION (RECOMPILE);

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[UserPaintInventory] i
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = i.[PaintId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = i.[UserId] AND f.[PaintId] = i.[PaintId]
    WHERE i.[UserId] = @UserId
      AND (@Favorite IS NULL OR (@Favorite = 1 AND f.[PaintId] IS NOT NULL) OR (@Favorite = 0 AND f.[PaintId] IS NULL))
    OPTION (RECOMPILE);
END
