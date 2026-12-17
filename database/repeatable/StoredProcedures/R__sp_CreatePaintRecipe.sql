CREATE OR ALTER PROCEDURE [dbo].[sp_CreatePaintRecipe]
    @UserId NVARCHAR(450),
    @Name NVARCHAR(256),
    @Description NVARCHAR(1024) = NULL,
    @Ingredients [dbo].[RecipeIngredientTableType] READONLY,
    @RecipeId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;

    BEGIN TRY
        INSERT INTO [dbo].[PaintRecipes] ([UserId], [Name], [Description])
        VALUES (@UserId, @Name, @Description);

        SET @RecipeId = SCOPE_IDENTITY();

        INSERT INTO [dbo].[RecipeIngredients] ([RecipeId], [PaintId], [Ratio], [Order])
        SELECT @RecipeId, [PaintId], [Ratio], [Order] FROM @Ingredients;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
