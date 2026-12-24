-- One of the user's projects. First result: the project (nothing when it is not theirs). Second result: its steps in order.
-- Third result: the steps' paints, in order. Fourth: its photos, oldest first. Fifth: the colors picked on them, in order.
-- A step keeps its paints or RecipeId when an Admin deleted the paint or the user deleted the recipe; the names are then NULL.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetProject] @ProjectId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Name], [Notes], [CreatedAt], [UpdatedAt]
    FROM [dbo].[vw_ActiveProjects] WHERE [Id] = @ProjectId AND [UserId] = @UserId;

    SELECT s.[Order], s.[Stage], s.[Note], s.[IsDone], s.[RecipeId], r.[Name] AS [RecipeName]
    FROM [dbo].[ProjectSteps] s
    JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = s.[ProjectId] AND pr.[UserId] = @UserId
    LEFT JOIN [dbo].[vw_ActiveRecipes] r ON r.[Id] = s.[RecipeId] AND r.[UserId] = @UserId
    WHERE s.[ProjectId] = @ProjectId
    ORDER BY s.[Order];

    SELECT s.[Order] AS [StepOrder], sp.[PaintId], p.[Name], p.[NameEs], b.[Name] AS [Brand], p.[BrandCode], p.[HexCode],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences]
    FROM [dbo].[ProjectSteps] s
    JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = s.[ProjectId] AND pr.[UserId] = @UserId
    JOIN [dbo].[ProjectStepPaints] sp ON sp.[StepId] = s.[Id]
    LEFT JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = sp.[PaintId]
    LEFT JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = p.[Id]
    WHERE s.[ProjectId] = @ProjectId
    ORDER BY s.[Order], sp.[Order];

    SELECT ph.[Id], ph.[Width], ph.[Height], ph.[CreatedAt]
    FROM [dbo].[ProjectPhotos] ph
    JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = ph.[ProjectId] AND pr.[UserId] = @UserId
    WHERE ph.[ProjectId] = @ProjectId
    ORDER BY ph.[Id];

    SELECT c.[PhotoId], c.[X], c.[Y], c.[HexCode] AS [PickedHex], c.[PaintId], p.[Name], p.[NameEs], b.[Name] AS [Brand], p.[BrandCode], p.[HexCode],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences]
    FROM [dbo].[ProjectPhotos] ph
    JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = ph.[ProjectId] AND pr.[UserId] = @UserId
    JOIN [dbo].[ProjectPhotoColors] c ON c.[PhotoId] = ph.[Id]
    LEFT JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = c.[PaintId]
    LEFT JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = p.[Id]
    WHERE ph.[ProjectId] = @ProjectId
    ORDER BY c.[PhotoId], c.[Order];
END
