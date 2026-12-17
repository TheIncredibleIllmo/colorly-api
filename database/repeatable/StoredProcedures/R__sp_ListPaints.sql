CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaints] @Skip INT = 0, @Take INT = 500
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    ORDER BY p.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END
