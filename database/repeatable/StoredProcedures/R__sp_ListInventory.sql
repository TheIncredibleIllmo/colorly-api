-- First result: one page of Existences, newest first unless @Sort says otherwise. Second result: how many pass the filters.
-- Filters as in fn_FilteredPaints, plus @Favorite (1 = only favorites, 0 = only the others).
-- @UseMatches = 1: only the paints in @Matches (the text search's answer; @Q is then NULL), best match first when @Sort = 0.
-- @Sort: 0 newest added, 1 name, 2 brand code, 3 color (by family, then light to dark).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListInventory] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 50,
    @BrandId INT = NULL, @Category NVARCHAR(64) = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Favorite BIT = NULL, @Sort TINYINT = 0,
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
    SELECT x.[Id], u.[AddedAt], m.[Rank], x.[Name], x.[BrandCodeNormalized],
           CASE x.[ColorFamily]
               WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
               WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
               ELSE 11 END,
           x.[LabL]
    FROM [dbo].[UserPaintInventory] u
    JOIN [dbo].[fn_FilteredPaints](@BrandId, NULL, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x ON x.[Id] = u.[PaintId]
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    WHERE u.[UserId] = @UserId AND (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Favorite IS NULL OR @Favorite = CASE WHEN EXISTS (
            SELECT 1 FROM [dbo].[UserFavorites] o WHERE o.[UserId] = @UserId AND o.[PaintId] = x.[Id]) THEN 1 ELSE 0 END);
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

    SELECT p.[Id] AS [PaintId], p.[Name], p.[NameEs], p.[HexCode], p.[BrandCode], p.[Category], p.[Finish], p.[ColorFamily],
           p.[IsDiscontinued], b.[Name] AS [Brand], i.[AddedAt], i.[Quantity], i.[IsLow],
           CAST(CASE WHEN f.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsFavorite]
    FROM #Page g
    JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = g.[Id]
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = g.[Id]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = g.[Id]
    ORDER BY g.[Row];

    SELECT @Total AS [Total];
END
