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
    -- Find and count first with only what the order needs, then read the details of one page (as sp_ListPaints does).
    CREATE TABLE #Found (
        [Id] INT NOT NULL PRIMARY KEY, [Date] DATETIME2 NULL, [Rank] INT NULL,
        [Name] NVARCHAR(64) COLLATE DATABASE_DEFAULT NULL, [Code] NVARCHAR(64) COLLATE DATABASE_DEFAULT NULL,
        [Family] TINYINT NOT NULL, [LabL] DECIMAL(5,2) NULL);

    INSERT INTO #Found ([Id], [Date], [Rank], [Name], [Code], [Family], [LabL])
    SELECT x.[Id], u.[SavedAt], m.[Rank], x.[Name], x.[BrandCodeNormalized],
           CASE x.[ColorFamily]
               WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
               WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
               ELSE 11 END,
           x.[LabL]
    FROM [dbo].[UserFavorites] u
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = u.[PaintId]
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    WHERE u.[UserId] = @UserId AND (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Owned IS NULL OR @Owned = CASE WHEN EXISTS (
            SELECT 1 FROM [dbo].[UserPaintInventory] o WHERE o.[UserId] = @UserId AND o.[PaintId] = x.[Id]) THEN 1 ELSE 0 END);
    DECLARE @Total INT = @@ROWCOUNT;

    CREATE TABLE #Page ([Row] INT IDENTITY(1,1) NOT NULL PRIMARY KEY, [Id] INT NOT NULL);
    INSERT INTO #Page ([Id])
    SELECT s.[Id] FROM #Found s
    ORDER BY
        CASE WHEN @Sort = 0 THEN s.[Rank] END, -- NULL for everything without a text search
        CASE WHEN @Sort = 1 THEN s.[Name] END,
        CASE WHEN @Sort = 2 THEN s.[Code] END,
        CASE WHEN @Sort = 3 THEN s.[Family] END,
        CASE WHEN @Sort = 3 THEN s.[LabL] END DESC,
        CASE WHEN @Sort IN (0, 4) THEN s.[Date] END DESC,
        s.[Name], s.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT p.[Id], p.[BrandId], b.[Name] AS [Brand], p.[Name], p.[NameEs], p.[BrandCode], p.[Category], p.[Finish], p.[ColorFamily],
           p.[HexCode], p.[RgbR], p.[RgbG], p.[RgbB], p.[ReleasedYear], p.[IsDiscontinued], f.[SavedAt],
           CAST(1 AS BIT) AS [IsFavorite],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences]
    FROM #Page g
    JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = g.[Id]
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = g.[Id]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = g.[Id]
    ORDER BY g.[Row];

    SELECT @Total AS [Total];
END
