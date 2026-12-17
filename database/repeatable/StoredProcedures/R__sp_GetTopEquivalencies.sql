CREATE OR ALTER PROCEDURE [dbo].[sp_GetTopEquivalencies]
    @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [EquivalentPaintId], [EquivalentPaintName], [EquivalentPaintBrand], [DeltaE], [ConfidencePercent]
    FROM [dbo].[vw_TopPaintEquivalencies]
    WHERE [SourcePaintId] = @PaintId AND [Rank] <= 3
    ORDER BY [Rank];
END
