CREATE OR ALTER PROCEDURE [dbo].[sp_ListInventory] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 50
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.[Id] AS [PaintId], p.[Name], p.[HexCode], p.[BrandCode], p.[IsDiscontinued],
           b.[Name] AS [Brand], i.[AddedAt],
           CAST(CASE WHEN f.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsFavorite],
           COUNT(*) OVER () AS [Total]
    FROM [dbo].[UserPaintInventory] i
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = i.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = i.[UserId] AND f.[PaintId] = i.[PaintId]
    WHERE i.[UserId] = @UserId
    ORDER BY i.[AddedAt] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END
