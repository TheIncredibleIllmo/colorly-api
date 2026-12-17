CREATE OR ALTER PROCEDURE [dbo].[sp_UpsertUser]
    @UserId NVARCHAR(450),        -- the token's oid claim
    @Email NVARCHAR(254) = NULL,  -- the token's email claim; NULL if absent
    @DisplayName NVARCHAR(256) = NULL -- the token's name claim; used only for a new row
AS
BEGIN
    SET NOCOUNT ON;

    -- Never let an email become the username: some flows put the email in the name claim,
    -- and the username is shown in places (the nav, Admin lists) where the email shouldn't be.
    DECLARE @Username NVARCHAR(32) =
        CASE WHEN NULLIF(LTRIM(RTRIM(@DisplayName)), '') IS NULL OR @DisplayName LIKE '%@%'
             THEN CONCAT('painter-', LEFT(@UserId, 8))
             ELSE LEFT(LTRIM(RTRIM(@DisplayName)), 32) END;

    UPDATE [dbo].[Users]
    SET [Email] = @Email, [UpdatedAt] = GETUTCDATE()
    WHERE [Id] = @UserId AND [IsDeleted] = 0 -- never write back over an erased account
      AND ([Email] IS NULL OR [Email] <> @Email) AND @Email IS NOT NULL;

    IF NOT EXISTS (SELECT 1 FROM [dbo].[Users] WHERE [Id] = @UserId)
    BEGIN
        BEGIN TRY
            INSERT INTO [dbo].[Users] ([Id], [Username], [Email]) VALUES (@UserId, @Username, @Email);
        END TRY
        BEGIN CATCH
            IF ERROR_NUMBER() <> 2627 THROW; -- a concurrent first request already inserted the row: fine
        END CATCH
    END

    -- Suspended and erased users are blocked: the API rejects their requests.
    SELECT [IsDeleted] AS [IsBlocked] FROM [dbo].[Users] WHERE [Id] = @UserId;
END
