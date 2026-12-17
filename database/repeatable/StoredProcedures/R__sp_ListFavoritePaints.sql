CREATE OR ALTER PROCEDURE [dbo].[sp_ListFavoritePaints] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand], f.[SavedAt]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = f.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE f.[UserId] = @UserId
    ORDER BY f.[SavedAt] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END
