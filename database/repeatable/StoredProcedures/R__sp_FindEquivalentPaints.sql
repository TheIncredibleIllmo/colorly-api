CREATE OR ALTER PROCEDURE [dbo].[sp_FindEquivalentPaints]
    @RgbR INT, @RgbG INT, @RgbB INT,
    @DeltaEThreshold FLOAT = 5.0,
    @TargetBrandId INT = NULL          -- recipe conversion: only paints of this brand
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @L FLOAT, @A FLOAT, @B FLOAT;
    SELECT @L = [L], @A = [A], @B = [B] FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB);  -- inline table-valued function, sRGB D65

    SELECT TOP (10) m.[PaintId], m.[Brand], m.[Name], m.[DeltaE],
           CAST(ROUND(100 - (m.[DeltaE] * 10.0), 0) AS INT) AS [Confidence],    -- same formula as vw_TopPaintEquivalencies
           CASE WHEN m.[DeltaE] <= 1 THEN 'Imperceptible'                         -- enum keys, never display text
                WHEN m.[DeltaE] <= 2 THEN 'ExcellentMatch'                        -- (see localization-strategy.md)
                WHEN m.[DeltaE] <= 5 THEN 'GoodMatch'
                ELSE 'PoorMatch' END AS [MatchQuality]
    FROM (
        SELECT p.[Id] AS [PaintId], b.[Name] AS [Brand], p.[Name],
               [dbo].[fn_DeltaE2000](@L, @A, @B, p.[LabL], p.[LabA], p.[LabB]) AS [DeltaE]
        FROM [dbo].[vw_ActivePaints] p
        JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
        WHERE @TargetBrandId IS NULL OR p.[BrandId] = @TargetBrandId
    ) m
    WHERE m.[DeltaE] <= @DeltaEThreshold
    ORDER BY m.[DeltaE];
END
