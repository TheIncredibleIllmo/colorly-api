CREATE OR ALTER PROCEDURE [dbo].[sp_RemoveFromInventory] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
END
