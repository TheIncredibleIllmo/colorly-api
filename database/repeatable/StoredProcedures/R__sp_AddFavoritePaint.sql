-- Idempotent. Returns whether the paint exists in the catalog, so the API can answer 404 for one that doesn't, and whether
-- a new favorite was refused because the user already has @MaxRows of them (NULL: no maximum).
CREATE OR ALTER PROCEDURE [dbo].[sp_AddFavoritePaint] @UserId NVARCHAR(450), @PaintId INT, @MaxRows INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PaintExists BIT = CASE WHEN EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] WHERE [Id] = @PaintId) THEN 1 ELSE 0 END;
    DECLARE @LimitReached BIT = 0;

    IF @PaintExists = 1 AND NOT EXISTS (SELECT 1 FROM [dbo].[UserFavorites] WHERE [UserId] = @UserId AND [PaintId] = @PaintId)
    BEGIN
        IF @MaxRows <= (SELECT COUNT(*) FROM [dbo].[UserFavorites] WHERE [UserId] = @UserId)
            SET @LimitReached = 1;
        ELSE
            INSERT INTO [dbo].[UserFavorites] ([UserId], [PaintId]) VALUES (@UserId, @PaintId);
    END

    SELECT @PaintExists AS [PaintExists], @LimitReached AS [LimitReached];
END
