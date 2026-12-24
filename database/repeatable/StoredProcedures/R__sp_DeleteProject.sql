-- Marks one of the user's projects as deleted. Its photos go for good: they are personal, and nothing shows them again.
CREATE OR ALTER PROCEDURE [dbo].[sp_DeleteProject] @ProjectId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Projects] SET [IsDeleted] = 1, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @ProjectId AND [UserId] = @UserId AND [IsDeleted] = 0;
    DECLARE @Affected INT = @@ROWCOUNT;
    IF @Affected > 0
        DELETE FROM [dbo].[ProjectPhotos] WHERE [ProjectId] = @ProjectId;
    SELECT @Affected AS [AffectedRows];
END
