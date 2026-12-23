CREATE OR ALTER PROCEDURE [dbo].[sp_DeleteProject] @ProjectId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Projects] SET [IsDeleted] = 1, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @ProjectId AND [UserId] = @UserId AND [IsDeleted] = 0;
    SELECT @@ROWCOUNT AS [AffectedRows];
END
