-- The closest paints to a color, nearest first. Used by camera match, paint detail and recipe conversion.
-- A paint with no color (a varnish, a medium) is never a match, and a color of NULL finds nothing.
-- There is no distance cut-off: when nothing is close the nearest paints still come back, marked PoorMatch.
CREATE OR ALTER PROCEDURE [dbo].[sp_FindEquivalentPaints]
    @RgbR INT, @RgbG INT, @RgbB INT,
    @TargetBrandId INT = NULL,         -- recipe conversion: only paints of this brand
    @ExcludeBrandId INT = NULL,        -- paint detail: the paint's own brand
    @Take INT = 10,
    @UserId NVARCHAR(450) = NULL       -- says whether this user favorited and owns each match; without it both are NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @L FLOAT, @A FLOAT, @B FLOAT;
    SELECT @L = [L], @A = [A], @B = [B] FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB);  -- inline table-valued function, sRGB D65

    SELECT TOP (@Take) m.[PaintId], m.[Brand], m.[Category], m.[Name], m.[HexCode], m.[IsDiscontinued], m.[DeltaE],
           CAST(CASE WHEN m.[DeltaE] >= 10 THEN 0 ELSE ROUND(100 - (m.[DeltaE] * 10.0), 0) END AS INT) AS [Confidence],
           CASE WHEN m.[DeltaE] <= 1 THEN 'Imperceptible'                         -- enum keys, never display text
                WHEN m.[DeltaE] <= 2 THEN 'ExcellentMatch'                        -- (see localization-strategy.md)
                WHEN m.[DeltaE] <= 5 THEN 'GoodMatch'
                ELSE 'PoorMatch' END AS [MatchQuality],
           CASE WHEN @UserId IS NULL THEN NULL WHEN EXISTS (SELECT 1 FROM [dbo].[UserFavorites] f WHERE f.[UserId] = @UserId AND f.[PaintId] = m.[PaintId])
                THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS [IsFavorite],
           CASE WHEN @UserId IS NULL THEN NULL WHEN EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] i WHERE i.[UserId] = @UserId AND i.[PaintId] = m.[PaintId])
                THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS [InExistences]
    FROM (
        SELECT p.[Id] AS [PaintId], b.[Name] AS [Brand], p.[Category], p.[Name], p.[HexCode], p.[IsDiscontinued],
               [dbo].[fn_DeltaE2000](@L, @A, @B, p.[LabL], p.[LabA], p.[LabB]) AS [DeltaE]
        FROM [dbo].[vw_ActivePaints] p
        JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
        WHERE p.[LabL] IS NOT NULL AND @RgbR IS NOT NULL
          AND (@TargetBrandId IS NULL OR p.[BrandId] = @TargetBrandId)
          AND (@ExcludeBrandId IS NULL OR p.[BrandId] <> @ExcludeBrandId)
    ) m
    ORDER BY m.[DeltaE], m.[PaintId];
END
