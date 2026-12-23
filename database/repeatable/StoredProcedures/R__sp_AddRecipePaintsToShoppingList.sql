-- Puts on the shopping list every paint the user's recipes need and the user does not own: one recipe, or all of them when
-- @RecipeId is NULL. A paint already on the list stays as it is. Stops at @MaxRows lines (NULL: no maximum).
-- Returns whether there was a recipe to read, how many paints were added, and whether some did not fit.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddRecipePaintsToShoppingList] @UserId NVARCHAR(450), @RecipeId INT = NULL, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @RecipeExists BIT = CASE WHEN @RecipeId IS NULL OR EXISTS (
        SELECT 1 FROM [dbo].[vw_ActiveRecipes] WHERE [Id] = @RecipeId AND [UserId] = @UserId) THEN 1 ELSE 0 END;

    SELECT DISTINCT p.[Id] AS [PaintId]
    INTO #Missing
    FROM [dbo].[vw_ActiveRecipes] r
    JOIN [dbo].[RecipeIngredients] i ON i.[RecipeId] = r.[Id]
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = i.[PaintId]
    WHERE r.[UserId] = @UserId AND (@RecipeId IS NULL OR r.[Id] = @RecipeId)
      AND NOT EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] o WHERE o.[UserId] = @UserId AND o.[PaintId] = p.[Id])
      AND NOT EXISTS (SELECT 1 FROM [dbo].[ShoppingListItems] s WHERE s.[UserId] = @UserId AND s.[PaintId] = p.[Id]);
    DECLARE @Missing INT = @@ROWCOUNT;

    DECLARE @Room INT = CASE WHEN @MaxRows IS NULL THEN @Missing
        ELSE @MaxRows - (SELECT COUNT(*) FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId) END;
    IF @Room < 0 SET @Room = 0;

    INSERT INTO [dbo].[ShoppingListItems] ([UserId], [PaintId])
    SELECT TOP (@Room) @UserId, [PaintId] FROM #Missing ORDER BY [PaintId];
    DECLARE @Added INT = @@ROWCOUNT;

    SELECT @RecipeExists AS [RecipeExists], @Added AS [Added],
           CAST(CASE WHEN @Added < @Missing THEN 1 ELSE 0 END AS BIT) AS [LimitReached];
END
