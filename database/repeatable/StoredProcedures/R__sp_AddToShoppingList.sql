-- Puts a paint on the shopping list or changes how many to buy. Returns whether the paint exists, and whether a new line was
-- refused because the list already has @MaxRows (NULL: no maximum).
-- @Quantity NULL: one pot if the paint is not on the list yet; an existing count stays as it is.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddToShoppingList] @UserId NVARCHAR(450), @PaintId INT, @Quantity INT = NULL, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;
    DECLARE @LimitReached BIT = 0;

    IF @PaintExists = 1
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
        BEGIN
            IF @MaxRows <= (SELECT COUNT(*) FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId)
                SET @LimitReached = 1;
            ELSE
                INSERT INTO [dbo].[ShoppingListItems] ([UserId], [PaintId], [Quantity]) VALUES (@UserId, @PaintId, ISNULL(@Quantity, 1));
        END
        ELSE IF @Quantity IS NOT NULL
            UPDATE [dbo].[ShoppingListItems] SET [Quantity] = @Quantity WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
    END

    SELECT @PaintExists AS [PaintExists], @LimitReached AS [LimitReached];
END
