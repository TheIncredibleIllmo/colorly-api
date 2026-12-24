CREATE OR ALTER PROCEDURE [dbo].[sp_EraseUser] @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    BEGIN TRANSACTION;

    BEGIN TRY
        UPDATE [dbo].[Users]
        SET [Email] = CONCAT('erased-', LEFT(@UserId, 200), '@deleted.local'),
            [Username] = 'Deleted User',
            [AvatarPath] = NULL,
            [IsDeleted] = 1,
            [ErasedAt] = COALESCE([ErasedAt], GETUTCDATE()),
            [UpdatedBy] = @UserId,
            [UpdatedAt] = GETUTCDATE()
        WHERE [Id] = @UserId;

        -- Removed for good, not hidden: a name or a note a person wrote can itself be personal. Projects first, because
        -- their steps point at recipes; steps, photos and ingredients go with their parent.
        DELETE FROM [dbo].[Projects] WHERE [UserId] = @UserId;
        DELETE FROM [dbo].[PaintRecipes] WHERE [UserId] = @UserId;
        DELETE FROM [dbo].[UserFavorites] WHERE [UserId] = @UserId;
        DELETE FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId;
        DELETE FROM [dbo].[ShoppingListItems] WHERE [UserId] = @UserId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
