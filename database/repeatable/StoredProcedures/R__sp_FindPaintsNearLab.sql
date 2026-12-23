-- The closest paints to a LAB color, nearest first: the color harmonies, whose targets are computed and may have no RGB color.
-- @OwnedOnly = 1: only paints in the user's Existences. The two flags are NULL without @UserId.
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintsNearLab]
    @L FLOAT, @A FLOAT, @B FLOAT, @ExcludePaintId INT = NULL, @UserId NVARCHAR(450) = NULL, @OwnedOnly BIT = 0, @Take INT = 3
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (@Take) m.[PaintId], m.[Brand], m.[Category], m.[Name], m.[HexCode], m.[IsDiscontinued], m.[DeltaE],
           CAST(CASE WHEN m.[DeltaE] >= 10 THEN 0 ELSE ROUND(100 - (m.[DeltaE] * 10.0), 0) END AS INT) AS [Confidence],
           CASE WHEN m.[DeltaE] <= 1 THEN 'Imperceptible'
                WHEN m.[DeltaE] <= 2 THEN 'ExcellentMatch'
                WHEN m.[DeltaE] <= 5 THEN 'GoodMatch'
                ELSE 'PoorMatch' END AS [MatchQuality],
           m.[IsFavorite], m.[InExistences]
    FROM (
        SELECT p.[Id] AS [PaintId], b.[Name] AS [Brand], p.[Category], p.[Name], p.[HexCode], p.[IsDiscontinued],
               [dbo].[fn_DeltaE2000](@L, @A, @B, p.[LabL], p.[LabA], p.[LabB]) AS [DeltaE],
               CASE WHEN @UserId IS NULL THEN NULL WHEN f.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [IsFavorite],
               CASE WHEN @UserId IS NULL THEN NULL WHEN i.[PaintId] IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS [InExistences]
        FROM [dbo].[vw_ActivePaints] p
        JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
        LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = p.[Id]
        LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = p.[Id]
        WHERE p.[LabL] IS NOT NULL
          AND (@ExcludePaintId IS NULL OR p.[Id] <> @ExcludePaintId)
          AND (@OwnedOnly = 0 OR i.[PaintId] IS NOT NULL)
    ) m
    ORDER BY m.[DeltaE], m.[PaintId];
END
