-- One user, suspended or erased included (see sp_SearchUsers). No row when there is no such user.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetUserById] @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Username], [Email], [AvatarPath], [IsDeleted], [ErasedAt], [CreatedAt]
    FROM [dbo].[Users]
    WHERE [Id] = @UserId;
END
