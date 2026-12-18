-- Returns how many users were suspended: 0 when there is no such user.
CREATE OR ALTER PROCEDURE [dbo].[sp_SuspendUser]
    @UserId NVARCHAR(450),
    @SuspendedBy NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [IsDeleted] = 1, [UpdatedBy] = @SuspendedBy, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId;

    SELECT @@ROWCOUNT AS [Suspended];
END
