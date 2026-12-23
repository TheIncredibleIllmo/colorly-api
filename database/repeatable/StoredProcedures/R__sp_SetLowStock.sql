-- Marks a paint in Existences as running low, or not. Marking it also puts it on the shopping list when there is room
-- (@MaxRows, NULL: no maximum); unmarking leaves the list alone. Returns whether the user owns the paint.
CREATE OR ALTER PROCEDURE [dbo].[sp_SetLowStock] @UserId NVARCHAR(450), @PaintId INT, @IsLow BIT, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[UserPaintInventory] SET [IsLow] = @IsLow WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
    DECLARE @Owned BIT = CASE WHEN @@ROWCOUNT = 1 THEN 1 ELSE 0 END;

    IF @Owned = 1 AND @IsLow = 1
       AND NOT EXISTS (SELECT 1 FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
       AND (@MaxRows IS NULL OR @MaxRows > (SELECT COUNT(*) FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId))
        INSERT INTO [dbo].[ShoppingListItems] ([UserId], [PaintId]) VALUES (@UserId, @PaintId);

    SELECT @Owned AS [Owned];
END
