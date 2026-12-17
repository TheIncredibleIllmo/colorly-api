CREATE OR ALTER PROCEDURE [dbo].[sp_AddToInventory] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
       AND EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId)
        INSERT INTO [dbo].[UserPaintInventory] ([UserId], [PaintId]) VALUES (@UserId, @PaintId);
END
