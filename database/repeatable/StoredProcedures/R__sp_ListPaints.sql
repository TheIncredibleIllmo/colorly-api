-- First result: one page of paints. Second result: how many match in total.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaints] @Skip INT = 0, @Take INT = 500, @Brand NVARCHAR(200) = NULL,
    @Category NVARCHAR(64) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE (@Brand IS NULL OR b.[Name] = @Brand) AND (@Category IS NULL OR p.[Category] = @Category)
    ORDER BY p.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE (@Brand IS NULL OR b.[Name] = @Brand) AND (@Category IS NULL OR p.[Category] = @Category);
END
