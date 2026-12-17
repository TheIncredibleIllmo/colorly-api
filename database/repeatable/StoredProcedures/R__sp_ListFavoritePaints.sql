-- First result: one page of favorites, newest first. Second result: how many there are in total.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListFavoritePaints] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand], f.[SavedAt]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = f.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE f.[UserId] = @UserId
    ORDER BY f.[SavedAt] DESC, p.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[UserFavorites] f
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = f.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE f.[UserId] = @UserId;
END
