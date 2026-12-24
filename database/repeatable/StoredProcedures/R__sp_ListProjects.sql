-- First result: one page of the user's projects, newest first, with how many steps each has and how many are done, and the
-- colors of its paints in order, and its first photo. Second result: how many projects there are.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListProjects] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT pr.[Id], pr.[Name], pr.[Notes], pr.[CreatedAt], pr.[UpdatedAt], x.[StepCount], x.[DoneCount], c.[HexCodes],
           (SELECT MIN(ph.[Id]) FROM [dbo].[ProjectPhotos] ph WHERE ph.[ProjectId] = pr.[Id]) AS [CoverPhotoId]
    FROM [dbo].[vw_ActiveProjects] pr
    CROSS APPLY (
        SELECT COUNT(*) AS [StepCount], COUNT(CASE WHEN s.[IsDone] = 1 THEN 1 END) AS [DoneCount]
        FROM [dbo].[ProjectSteps] s
        WHERE s.[ProjectId] = pr.[Id]) x
    CROSS APPLY (
        SELECT STRING_AGG(CAST(p.[HexCode] AS NVARCHAR(MAX)), ',') WITHIN GROUP (ORDER BY s.[Order], sp.[Order]) AS [HexCodes]
        FROM [dbo].[ProjectSteps] s
        JOIN [dbo].[ProjectStepPaints] sp ON sp.[StepId] = s.[Id]
        JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = sp.[PaintId]
        WHERE s.[ProjectId] = pr.[Id]) c
    WHERE pr.[UserId] = @UserId
    ORDER BY pr.[CreatedAt] DESC, pr.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total] FROM [dbo].[vw_ActiveProjects] WHERE [UserId] = @UserId;
END
