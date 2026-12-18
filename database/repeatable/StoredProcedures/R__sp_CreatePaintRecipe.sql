CREATE OR ALTER PROCEDURE [dbo].[sp_CreatePaintRecipe]
    @UserId NVARCHAR(450),
    @Name NVARCHAR(MAX),          -- MAX so a value over the column size fails instead of being cut
    @Description NVARCHAR(MAX) = NULL,
    @Ingredients [dbo].[RecipeIngredientTableType] READONLY,
    @RecipeId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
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
