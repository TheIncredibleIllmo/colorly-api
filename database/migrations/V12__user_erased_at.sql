-- When the user erased their own account (GDPR). NULL for every account that was not erased: a suspended account has
-- IsDeleted = 1 and ErasedAt NULL, so an Admin can restore it; an erased one has both and cannot be restored.
-- Purely additive: no rollback script. See docs/database/schema.md ("Suspending a user").
ALTER TABLE [dbo].[Users] ADD [ErasedAt] DATETIME NULL;
GO

-- Accounts erased before this column existed: sp_EraseUser wrote this address and name.
UPDATE [dbo].[Users]
SET [ErasedAt] = COALESCE([UpdatedAt], GETUTCDATE())
WHERE [IsDeleted] = 1 AND [Username] = 'Deleted User' AND [Email] LIKE 'erased-%@deleted.local';
