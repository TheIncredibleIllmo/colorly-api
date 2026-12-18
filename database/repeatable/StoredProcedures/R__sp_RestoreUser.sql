-- Lifts an Admin's suspension. An erased account (ErasedAt set) is never restored: its personal data is gone.
-- Returns 'Restored' (also when the account was not suspended), 'Erased' or 'NotFound'.
CREATE OR ALTER PROCEDURE [dbo].[sp_RestoreUser]
    @UserId NVARCHAR(450),
    @RestoredBy NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Users]
    SET [IsDeleted] = 0, [UpdatedBy] = @RestoredBy, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId AND [IsDeleted] = 1 AND [ErasedAt] IS NULL;

    SELECT CASE
        WHEN NOT EXISTS (SELECT 1 FROM [dbo].[Users] WHERE [Id] = @UserId) THEN 'NotFound'
        WHEN EXISTS (SELECT 1 FROM [dbo].[Users] WHERE [Id] = @UserId AND [ErasedAt] IS NOT NULL) THEN 'Erased'
        ELSE 'Restored'
    END AS [Outcome];
END
