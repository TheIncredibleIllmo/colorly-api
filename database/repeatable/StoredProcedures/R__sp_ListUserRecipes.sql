-- First result: one page of the caller's recipes, newest first, with what a list card shows: how many ingredients
-- and their swatch colors in order. Second result: how many recipes there are in total.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListUserRecipes]
    @UserId NVARCHAR(450),
    @Skip INT = 0,
    @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT r.[Id], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt],
           x.[IngredientCount], x.[HexCodes]
    FROM [dbo].[vw_ActiveRecipes] r
    CROSS APPLY (
        -- Reads the Paints base table on purpose, like sp_GetRecipeById: a removed paint stays in its recipes.
        SELECT COUNT(*) AS [IngredientCount],
               STRING_AGG(p.[HexCode], ',') WITHIN GROUP (ORDER BY i.[Order]) AS [HexCodes]
        FROM [dbo].[RecipeIngredients] i
        JOIN [dbo].[Paints] p ON p.[Id] = i.[PaintId]
        WHERE i.[RecipeId] = r.[Id]) x
    WHERE r.[UserId] = @UserId
    ORDER BY r.[CreatedAt] DESC, r.[Id] DESC   -- idx_user_recipes order, with the id breaking ties
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total] FROM [dbo].[vw_ActiveRecipes] WHERE [UserId] = @UserId;
END
