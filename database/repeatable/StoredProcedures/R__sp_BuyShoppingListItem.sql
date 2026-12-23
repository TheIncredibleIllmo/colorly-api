-- "Bought": takes a paint off the shopping list and adds its pots to Existences, both or neither. The paint is no longer low.
-- Returns whether it was on the list, whether a new paint was refused because the user owns @MaxRows already (NULL: no
-- maximum), and how many pots the user has now.
CREATE OR ALTER PROCEDURE [dbo].[sp_BuyShoppingListItem] @UserId NVARCHAR(450), @PaintId INT, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @Bought INT, @Pots INT = 0, @LimitReached BIT = 0;

    BEGIN TRANSACTION;
    BEGIN TRY
        SELECT @Bought = [Quantity] FROM [dbo].[ShoppingListItems] WITH (UPDLOCK) WHERE [UserId] = @UserId AND [PaintId] = @PaintId;

        IF @Bought IS NOT NULL
        BEGIN
            UPDATE [dbo].[UserPaintInventory]
            SET [Quantity] = CASE WHEN [Quantity] + @Bought > 999 THEN 999 ELSE [Quantity] + @Bought END, [IsLow] = 0
            WHERE [UserId] = @UserId AND [PaintId] = @PaintId;

            IF @@ROWCOUNT = 0
            BEGIN
                IF @MaxRows <= (SELECT COUNT(*) FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId)
                    SET @LimitReached = 1;
                ELSE
                    INSERT INTO [dbo].[UserPaintInventory] ([UserId], [PaintId], [Quantity]) VALUES (@UserId, @PaintId, @Bought);
            END

            IF @LimitReached = 0
                DELETE FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
        END

        SELECT @Pots = [Quantity] FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT CAST(CASE WHEN @Bought IS NULL THEN 0 ELSE 1 END AS BIT) AS [WasOnList], @LimitReached AS [LimitReached], @Pots AS [Quantity];
END
