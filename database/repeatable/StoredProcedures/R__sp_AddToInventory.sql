-- Idempotent. Returns whether the paint exists in the catalog, so the API can answer 404 for one that doesn't.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddToInventory] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;

    IF @PaintExists = 1 AND NOT EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
        INSERT INTO [dbo].[UserPaintInventory] ([UserId], [PaintId]) VALUES (@UserId, @PaintId);

    SELECT @PaintExists AS [PaintExists];
END
