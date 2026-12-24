-- The catalog list behind Explore. First result: one page of paints. Second result: how many pass the filters.
-- @Sort: 0 brand, then the brand's own order, 1 name, 2 brand, then brand code, 3 color (by family, then light to dark),
-- 4 newest first (when the paint was added to the catalog), 5 barcode (the first bottle's), 6 brand name.
-- @Reverse = 1 turns the chosen order round (Admin's sortable columns); it does nothing for @Sort = 0.
-- With @UserId, each paint says whether the user favorited it and owns it, and @Owned / @Favorite (1 = only those,
-- 0 = only the others) filter on that. Without it, both flags are NULL and the result is the same for everyone.
-- @UseMatches = 1: only the paints in @Matches (the text search's answer, see sp_ListPaintSearchDocuments), and with @Sort = 0
-- the best match comes first. The caller then leaves @Q NULL; @Q is the plain LIKE the API falls back to when the
-- search engine is down or finds nothing.
-- Three small steps, not one big query: find and count the paints with only what the order needs, put one page in order,
-- then read the details of that page. As one query it looked up a barcode for every paint in the catalog and took 5 to 11
-- seconds on the smallest Azure database; CatalogCostTests keeps it cheap.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaints] @Skip INT = 0, @Take INT = 500, @Brand NVARCHAR(200) = NULL,
    @Category NVARCHAR(64) = NULL, @BrandId INT = NULL, @Q NVARCHAR(64) = NULL, @Finish NVARCHAR(64) = NULL,
    @ColorFamily NVARCHAR(16) = NULL, @Discontinued BIT = NULL, @Sort TINYINT = 0,
    @UserId NVARCHAR(450) = NULL, @Owned BIT = NULL, @Favorite BIT = NULL,
    @UseMatches BIT = 0, @Matches [dbo].[PaintMatchTableType] READONLY, @Reverse BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    IF @Sort = 0 SET @Reverse = 0;

    -- Text1, Text2, Num1 and Num2 hold what the chosen order compares, smallest first; the other columns break ties.
    CREATE TABLE #Found (
        [Id] INT NOT NULL PRIMARY KEY,
        [Text1] NVARCHAR(200) COLLATE DATABASE_DEFAULT NULL, [Text2] NVARCHAR(64) COLLATE DATABASE_DEFAULT NULL,
        [Num1] FLOAT NULL, [Num2] FLOAT NULL,
        [Brand] NVARCHAR(200) COLLATE DATABASE_DEFAULT NULL, [Position] INT NOT NULL,
        [Code] NVARCHAR(64) COLLATE DATABASE_DEFAULT NULL, [Name] NVARCHAR(64) COLLATE DATABASE_DEFAULT NULL);

    INSERT INTO #Found ([Id], [Text1], [Text2], [Num1], [Num2], [Brand], [Position], [Code], [Name])
    SELECT x.[Id],
           CASE @Sort WHEN 1 THEN x.[Name] WHEN 2 THEN x.[Brand] WHEN 5 THEN k.[Barcode] WHEN 6 THEN x.[Brand] END,
           CASE @Sort WHEN 2 THEN x.[BrandCodeNormalized] END,
           CASE @Sort
               WHEN 0 THEN m.[Rank]
               WHEN 3 THEN CASE x.[ColorFamily]
                   WHEN N'Red' THEN 1 WHEN N'Orange' THEN 2 WHEN N'Yellow' THEN 3 WHEN N'Green' THEN 4 WHEN N'Blue' THEN 5
                   WHEN N'Purple' THEN 6 WHEN N'Pink' THEN 7 WHEN N'Brown' THEN 8 WHEN N'White' THEN 9 WHEN N'Grey' THEN 10
                   ELSE 11 END
               WHEN 4 THEN -CAST(CAST(x.[CreatedAt] AS DATETIME) AS FLOAT) END,
           CASE @Sort WHEN 3 THEN -x.[LabL] END,
           x.[Brand], ISNULL(x.[Position], 2147483647), x.[BrandCodeNormalized], x.[Name]
    FROM [dbo].[fn_FilteredPaints](@BrandId, @Brand, @Category, @Q, @Finish, @ColorFamily, @Discontinued) x
    LEFT JOIN @Matches m ON m.[PaintId] = x.[Id]
    LEFT JOIN ( -- every paint's first barcode, only for the order that needs it
        SELECT pk.[PaintId], pk.[Barcode], ROW_NUMBER() OVER (PARTITION BY pk.[PaintId] ORDER BY pk.[Id]) AS [Nth]
        FROM [dbo].[PaintPackages] pk WHERE pk.[Barcode] IS NOT NULL
    ) k ON k.[PaintId] = x.[Id] AND k.[Nth] = 1 AND @Sort = 5
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[Id] AND @Owned IS NOT NULL
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[Id] AND @Favorite IS NOT NULL
    WHERE (@UseMatches = 0 OR m.[PaintId] IS NOT NULL)
      AND (@Owned IS NULL OR @Owned = CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END)
      AND (@Favorite IS NULL OR @Favorite = CASE WHEN f.[PaintId] IS NULL THEN 0 ELSE 1 END);
    DECLARE @Total INT = @@ROWCOUNT;

    CREATE TABLE #Page ([Row] INT IDENTITY(1,1) NOT NULL PRIMARY KEY, [Id] INT NOT NULL);
    INSERT INTO #Page ([Id])
    SELECT s.[Id] FROM #Found s
    ORDER BY
        CASE WHEN @Reverse = 0 THEN s.[Text1] END, CASE WHEN @Reverse = 1 THEN s.[Text1] END DESC,
        CASE WHEN @Reverse = 0 THEN s.[Text2] END, CASE WHEN @Reverse = 1 THEN s.[Text2] END DESC,
        CASE WHEN @Reverse = 0 THEN s.[Num1] END, CASE WHEN @Reverse = 1 THEN s.[Num1] END DESC,
        CASE WHEN @Reverse = 0 THEN s.[Num2] END, CASE WHEN @Reverse = 1 THEN s.[Num2] END DESC,
        s.[Brand], s.[Position], s.[Code], s.[Name], s.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT p.[Id], p.[BrandId], b.[Name] AS [Brand], p.[Name], p.[NameEs], p.[BrandCode], p.[Category], p.[Finish], p.[ColorFamily],
           p.[HexCode], p.[RgbR], p.[RgbG], p.[RgbB], p.[ReleasedYear], p.[IsDiscontinued],
           TODATETIMEOFFSET(p.[CreatedAt], 0) AS [CreatedAt], -- stored as UTC
           (SELECT TOP (1) pk.[Barcode] FROM [dbo].[PaintPackages] pk
            WHERE pk.[PaintId] = p.[Id] AND pk.[Barcode] IS NOT NULL ORDER BY pk.[Id]) AS [Barcode],
           CASE WHEN @UserId IS NULL THEN NULL WHEN f.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [IsFavorite],
           CASE WHEN @UserId IS NULL THEN NULL WHEN i.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [InExistences]
    FROM #Page g
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = g.[Id]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = p.[Id]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = p.[Id]
    ORDER BY g.[Row];

    SELECT @Total AS [Total];
END
