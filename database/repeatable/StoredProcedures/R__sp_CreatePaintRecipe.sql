-- @RecipeId comes back NULL, and nothing is saved, when the user already has @MaxRows recipes (NULL: no maximum).
-- Deleted recipes stay in the table, so they have a maximum too (four times as many): deleting and creating in a loop
-- cannot fill the database.
CREATE OR ALTER PROCEDURE [dbo].[sp_CreatePaintRecipe]
    @UserId NVARCHAR(450),
    @Name NVARCHAR(MAX),          -- MAX so a value over the column size fails instead of being cut
    @Description NVARCHAR(MAX) = NULL,
    @Ingredients [dbo].[RecipeIngredientTableType] READONLY,
    @RecipeId INT OUTPUT,
    @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open

    IF @MaxRows <= (SELECT COUNT(*) FROM [dbo].[PaintRecipes] WHERE [UserId] = @UserId AND [IsDeleted] = 0)
       OR @MaxRows * 4 <= (SELECT COUNT(*) FROM [dbo].[PaintRecipes] WHERE [UserId] = @UserId)
    BEGIN
        SET @RecipeId = NULL;
        RETURN;
    END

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
