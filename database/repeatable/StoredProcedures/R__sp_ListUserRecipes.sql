-- First result: one page of the caller's recipes, newest first, with what a list card shows: how many ingredients
-- and their swatch colors in order (a deleted paint's line is not counted or shown; MissingIngredients counts them). Second result: how many recipes there are in total.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListUserRecipes]
    @UserId NVARCHAR(450),
    @Skip INT = 0,
    @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT r.[Id], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt],
           x.[IngredientCount], x.[MissingIngredients], x.[HexCodes]
    FROM [dbo].[vw_ActiveRecipes] r
    CROSS APPLY (
        -- Reads the Paints base table to count the lines whose paint was deleted, like sp_GetRecipeById.
        SELECT COUNT(CASE WHEN p.[IsDeleted] = 0 THEN 1 END) AS [IngredientCount],
               COUNT(CASE WHEN p.[IsDeleted] = 1 THEN 1 END) AS [MissingIngredients],
               STRING_AGG(CASE WHEN p.[IsDeleted] = 0 THEN p.[HexCode] END, ',') WITHIN GROUP (ORDER BY i.[Order]) AS [HexCodes]
        FROM [dbo].[RecipeIngredients] i
        JOIN [dbo].[Paints] p ON p.[Id] = i.[PaintId]
        WHERE i.[RecipeId] = r.[Id]) x
    WHERE r.[UserId] = @UserId
    ORDER BY r.[CreatedAt] DESC, r.[Id] DESC   -- idx_user_recipes order, with the id breaking ties
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total] FROM [dbo].[vw_ActiveRecipes] WHERE [UserId] = @UserId;
END
