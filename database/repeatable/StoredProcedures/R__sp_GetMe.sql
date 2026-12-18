-- The signed-in person's own profile. No row for an unknown, suspended or erased user.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetMe] @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Username], [PreferredLocale], [AvatarPath]
    FROM [dbo].[vw_ActiveUsers]
    WHERE [Id] = @UserId;
END
