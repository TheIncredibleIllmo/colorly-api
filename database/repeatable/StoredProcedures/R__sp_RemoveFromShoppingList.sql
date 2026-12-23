CREATE OR ALTER PROCEDURE [dbo].[sp_RemoveFromShoppingList] @UserId NVARCHAR(450), @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
END
