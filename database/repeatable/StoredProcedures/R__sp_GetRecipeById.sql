CREATE OR ALTER PROCEDURE [dbo].[sp_GetRecipeById]
    @RecipeId INT,
    @UserId NVARCHAR(450),
    @IsAdmin BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT r.[Id], r.[UserId], r.[Name], r.[Description], r.[CreatedAt], r.[UpdatedAt]
    FROM [dbo].[vw_ActiveRecipes] r
    WHERE r.[Id] = @RecipeId AND (r.[UserId] = @UserId OR @IsAdmin = 1);

    -- Reads the Paints base table on purpose: a paint later removed from the catalog must stay in
    -- the recipes that use it, or their ratios no longer add up to 1.
    SELECT i.[PaintId], i.[Ratio], i.[Order], p.*, b.[Name] AS [Brand]
    FROM [dbo].[RecipeIngredients] i
    JOIN [dbo].[vw_ActiveRecipes] r ON r.[Id] = i.[RecipeId]
    JOIN [dbo].[Paints] p ON p.[Id] = i.[PaintId]
    JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    WHERE r.[Id] = @RecipeId AND (r.[UserId] = @UserId OR @IsAdmin = 1)
    ORDER BY i.[Order];
END
