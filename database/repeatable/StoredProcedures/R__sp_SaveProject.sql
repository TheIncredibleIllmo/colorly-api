-- Creates a project (@ProjectId NULL) or replaces one with all its steps. A step's paints (@StepPaints, up to six each, told
-- apart by StepOrder) must be in the catalog and its recipe must be the user's own. @Outcome: 0 saved, 1 no such project,
-- 2 the user already has @MaxRows projects (NULL: no maximum), 3 a step names a paint or recipe that does not exist.
-- Deleted projects stay in the table, so they have a maximum too (four times as many), as recipes do.
CREATE OR ALTER PROCEDURE [dbo].[sp_SaveProject]
    @UserId NVARCHAR(450),
    @Name NVARCHAR(MAX),          -- MAX so a value over the column size fails instead of being cut
    @Notes NVARCHAR(MAX) = NULL,
    @Steps [dbo].[ProjectStepTableType] READONLY,
    @StepPaints [dbo].[ProjectStepPaintTableType] READONLY,
    @MaxRows INT = NULL,
    @ProjectId INT OUTPUT,
    @Outcome INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    SET @Outcome = 0;

    IF EXISTS (SELECT 1 FROM @StepPaints s WHERE NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] p WHERE p.[Id] = s.[PaintId]))
       OR EXISTS (SELECT 1 FROM @Steps s WHERE s.[RecipeId] IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActiveRecipes] r WHERE r.[Id] = s.[RecipeId] AND r.[UserId] = @UserId))
    BEGIN
        SET @Outcome = 3;
        RETURN;
    END

    IF @ProjectId IS NULL AND (
           @MaxRows <= (SELECT COUNT(*) FROM [dbo].[Projects] WHERE [UserId] = @UserId AND [IsDeleted] = 0)
        OR @MaxRows * 4 <= (SELECT COUNT(*) FROM [dbo].[Projects] WHERE [UserId] = @UserId))
    BEGIN
        SET @Outcome = 2;
        RETURN;
    END

    BEGIN TRANSACTION;
    BEGIN TRY
        IF @ProjectId IS NULL
        BEGIN
            INSERT INTO [dbo].[Projects] ([UserId], [Name], [Notes]) VALUES (@UserId, @Name, @Notes);
            SET @ProjectId = SCOPE_IDENTITY();
        END
        ELSE
        BEGIN
            UPDATE [dbo].[Projects] SET [Name] = @Name, [Notes] = @Notes, [UpdatedAt] = GETUTCDATE()
            WHERE [Id] = @ProjectId AND [UserId] = @UserId AND [IsDeleted] = 0;
            IF @@ROWCOUNT = 0
                SET @Outcome = 1;
            ELSE
                DELETE FROM [dbo].[ProjectSteps] WHERE [ProjectId] = @ProjectId; -- their paints go with them
        END

        IF @Outcome = 0
        BEGIN
            INSERT INTO [dbo].[ProjectSteps] ([ProjectId], [Order], [Stage], [RecipeId], [Note], [IsDone])
            SELECT @ProjectId, [Order], [Stage], [RecipeId], [Note], [IsDone] FROM @Steps;

            INSERT INTO [dbo].[ProjectStepPaints] ([StepId], [Order], [PaintId])
            SELECT s.[Id], p.[Order], p.[PaintId]
            FROM @StepPaints p
            JOIN [dbo].[ProjectSteps] s ON s.[ProjectId] = @ProjectId AND s.[Order] = p.[StepOrder];
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
