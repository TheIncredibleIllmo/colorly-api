CREATE OR ALTER PROCEDURE [dbo].[sp_GetRecipeById]
    @RecipeId INT,
    @UserId NVARCHAR(450),
    @IsAdmin BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    -- MissingIngredients: how many of the recipe's lines are hidden because an Admin deleted their paint. The lines stay
    -- in the table (the purge removes them later); saving the recipe replaces them all, and the count goes with them.
    SELECT r.[Id], r.[UserId], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt],
           (SELECT COUNT(*) FROM [dbo].[RecipeIngredients] i
            JOIN [dbo].[Paints] p ON p.[Id] = i.[PaintId]
            WHERE i.[RecipeId] = r.[Id] AND p.[IsDeleted] = 1) AS [MissingIngredients]
    FROM [dbo].[vw_ActiveRecipes] r
    WHERE r.[Id] = @RecipeId AND (r.[UserId] = @UserId OR @IsAdmin = 1);

    -- A deleted paint is hidden here, so the remaining ratios no longer add up to 1; the owner fixes that when editing.
    SELECT i.[PaintId], i.[Ratio], i.[Order], p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN o.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences] -- the caller's own
    FROM [dbo].[RecipeIngredients] i
    JOIN [dbo].[vw_ActiveRecipes] r ON r.[Id] = i.[RecipeId]
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = i.[PaintId]
    JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] o ON o.[UserId] = @UserId AND o.[PaintId] = p.[Id]
    WHERE r.[Id] = @RecipeId AND (r.[UserId] = @UserId OR @IsAdmin = 1)
    ORDER BY i.[Order];
END
