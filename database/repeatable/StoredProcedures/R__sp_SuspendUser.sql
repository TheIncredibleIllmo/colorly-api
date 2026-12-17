CREATE OR ALTER PROCEDURE [dbo].[sp_SuspendUser]
    @UserId NVARCHAR(450),
    @SuspendedBy NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [IsDeleted] = 1, [UpdatedBy] = @SuspendedBy, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId;
END
