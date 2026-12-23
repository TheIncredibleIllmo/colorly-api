-- Adds @Delta pots of a paint (or takes them away), in one step, so a fast scanner never loses a count. At zero pots the paint
-- leaves Existences, which is also how "Undo" of a first scan works. Returns whether the paint exists, whether a new paint was
-- refused because the user owns @MaxRows already (NULL: no maximum), and how many pots there are now.
CREATE OR ALTER PROCEDURE [dbo].[sp_AdjustInventory] @UserId NVARCHAR(450), @PaintId INT, @Delta INT, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;
    DECLARE @LimitReached BIT = 0, @Pots INT = 0;

    IF @PaintExists = 1
    BEGIN
        BEGIN TRANSACTION;
        BEGIN TRY
            -- The range lock keeps two first scans at the same moment from both inserting.
            SELECT @Pots = [Quantity] FROM [dbo].[UserPaintInventory] WITH (UPDLOCK, HOLDLOCK) WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
            DECLARE @Owned BIT = CASE WHEN @@ROWCOUNT = 1 THEN 1 ELSE 0 END;
            DECLARE @Next INT = @Pots + @Delta;
            IF @Next > 999 SET @Next = 999;
            IF @Next < 0 SET @Next = 0;

            IF @Next = 0
                DELETE FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
            ELSE IF @Owned = 1
                UPDATE [dbo].[UserPaintInventory] SET [Quantity] = @Next WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
            ELSE IF @MaxRows <= (SELECT COUNT(*) FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId)
            BEGIN
                SET @LimitReached = 1;
                SET @Next = 0;
            END
            ELSE
                INSERT INTO [dbo].[UserPaintInventory] ([UserId], [PaintId], [Quantity]) VALUES (@UserId, @PaintId, @Next);

            SET @Pots = @Next;
            COMMIT TRANSACTION;
        END TRY
        BEGIN CATCH
            ROLLBACK TRANSACTION;
            THROW;
        END CATCH
    END

    SELECT @PaintExists AS [PaintExists], @LimitReached AS [LimitReached], @Pots AS [Quantity];
END
