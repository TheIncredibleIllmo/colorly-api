CREATE OR ALTER PROCEDURE [dbo].[sp_DeleteRecipe] @RecipeId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[PaintRecipes]
    SET [IsDeleted] = 1, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @RecipeId AND [UserId] = @UserId AND [IsDeleted] = 0;
    SELECT @@ROWCOUNT AS [AffectedRows];
END
