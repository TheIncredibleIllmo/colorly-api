CREATE OR ALTER PROCEDURE [dbo].[sp_UpdateRecipe]
    @RecipeId INT,
    @UserId NVARCHAR(450),
    @Name NVARCHAR(MAX),          -- MAX so a value over the column size fails instead of being cut
    @Description NVARCHAR(MAX) = NULL,
    @Ingredients [dbo].[RecipeIngredientTableType] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @Rows INT;
    BEGIN TRANSACTION;

    BEGIN TRY
        UPDATE [dbo].[PaintRecipes]
        SET [Name] = @Name, [Description] = @Description, [UpdatedAt] = GETUTCDATE()
        WHERE [Id] = @RecipeId AND [UserId] = @UserId AND [IsDeleted] = 0;
        SET @Rows = @@ROWCOUNT;

        IF @Rows = 1
        BEGIN
            DELETE FROM [dbo].[RecipeIngredients] WHERE [RecipeId] = @RecipeId;
            INSERT INTO [dbo].[RecipeIngredients] ([RecipeId], [PaintId], [Ratio], [Order])
            SELECT @RecipeId, [PaintId], [Ratio], [Order] FROM @Ingredients;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Rows AS [AffectedRows];
END
