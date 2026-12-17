CREATE OR ALTER PROCEDURE [dbo].[sp_ListUserRecipes]
    @UserId NVARCHAR(450),
    @Skip INT = 0,
    @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT r.[Id], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt],
           COUNT(*) OVER () AS [Total]
    FROM [dbo].[vw_ActiveRecipes] r
    WHERE r.[UserId] = @UserId
    ORDER BY r.[CreatedAt] DESC          -- matches idx_user_recipes exactly, so this is an index-ordered scan, not a sort
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END
