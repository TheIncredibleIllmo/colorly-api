CREATE OR ALTER PROCEDURE [dbo].[sp_UpdateUserAvatar] @UserId NVARCHAR(450), @AvatarPath NVARCHAR(200)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [AvatarPath] = @AvatarPath, [UpdatedBy] = @UserId, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId AND [IsDeleted] = 0;
END
