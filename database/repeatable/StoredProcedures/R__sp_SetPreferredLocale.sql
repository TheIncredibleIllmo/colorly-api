-- The language a person chose ('en' or 'es'). No row is changed for an unknown or suspended user.
CREATE OR ALTER PROCEDURE [dbo].[sp_SetPreferredLocale] @UserId NVARCHAR(450), @Locale NVARCHAR(8)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [PreferredLocale] = @Locale, [UpdatedBy] = @UserId, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId AND [IsDeleted] = 0;
    SELECT @@ROWCOUNT AS [Changed];
END
