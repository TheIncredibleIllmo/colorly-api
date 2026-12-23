-- One of the user's projects. First result: the project (nothing when it is not theirs). Second result: its steps in order.
-- A step keeps its PaintId or RecipeId when an Admin deleted the paint or the user deleted the recipe; the names are then NULL.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetProject] @ProjectId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Name], [Notes], [CreatedAt], [UpdatedAt]
    FROM [dbo].[vw_ActiveProjects] WHERE [Id] = @ProjectId AND [UserId] = @UserId;

    SELECT s.[Order], s.[Stage], s.[Note], s.[IsDone], s.[PaintId], s.[RecipeId],
           p.[Name] AS [PaintName], p.[NameEs] AS [PaintNameEs], b.[Name] AS [PaintBrand], p.[BrandCode] AS [PaintCode], p.[HexCode] AS [PaintHex],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences],
           r.[Name] AS [RecipeName]
    FROM [dbo].[ProjectSteps] s
    JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = s.[ProjectId] AND pr.[UserId] = @UserId
    LEFT JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = s.[PaintId]
    LEFT JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = p.[Id]
    LEFT JOIN [dbo].[vw_ActiveRecipes] r ON r.[Id] = s.[RecipeId] AND r.[UserId] = @UserId
    WHERE s.[ProjectId] = @ProjectId
    ORDER BY s.[Order];
END
