CREATE OR ALTER PROCEDURE [dbo].[sp_GetPaintById] @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE p.[Id] = @PaintId;
END
