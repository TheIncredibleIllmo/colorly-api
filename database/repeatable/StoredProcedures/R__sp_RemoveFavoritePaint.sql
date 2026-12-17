CREATE OR ALTER PROCEDURE [dbo].[sp_RemoveFavoritePaint] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[UserFavorites] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
END
