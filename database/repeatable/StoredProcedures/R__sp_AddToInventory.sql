-- Idempotent. Returns whether the paint exists in the catalog, so the API can answer 404 for one that doesn't, and whether
-- a new paint was refused because the user already owns @MaxRows of them (NULL: no maximum).
-- @Quantity NULL: add one pot if the paint is not owned yet and leave an existing count alone. A number sets the count.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddToInventory] @UserId NVARCHAR(450), @PaintId INT, @Quantity INT = NULL, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;
    DECLARE @LimitReached BIT = 0;

    IF @PaintExists = 1
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
        BEGIN
            IF @MaxRows <= (SELECT COUNT(*) FROM [dbo].[UserPaintInventory] WHERE [UserId] = @UserId)
                SET @LimitReached = 1;
            ELSE
                INSERT INTO [dbo].[UserPaintInventory] ([UserId], [PaintId], [Quantity]) VALUES (@UserId, @PaintId, ISNULL(@Quantity, 1));
        END
        ELSE IF @Quantity IS NOT NULL
            UPDATE [dbo].[UserPaintInventory] SET [Quantity] = @Quantity WHERE [UserId] = @UserId AND [PaintId] = @PaintId;
    END

    SELECT @PaintExists AS [PaintExists], @LimitReached AS [LimitReached];
END
