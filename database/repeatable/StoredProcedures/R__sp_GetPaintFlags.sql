-- Which of the given paints (comma-separated ids) the user favorited and owns. Paints with neither are not returned.
-- Lets a cached, shared page of paints be marked for one signed-in user without caching the page per user.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetPaintFlags] @UserId NVARCHAR(450), @PaintIds NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT x.[PaintId],
           CAST(CASE WHEN f.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsFavorite],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [InExistences]
    FROM (SELECT DISTINCT CAST([value] AS INT) AS [PaintId] FROM STRING_SPLIT(@PaintIds, N',') WHERE [value] <> N'') x
    LEFT JOIN [dbo].[UserFavorites] f ON f.[UserId] = @UserId AND f.[PaintId] = x.[PaintId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = @UserId AND i.[PaintId] = x.[PaintId]
    WHERE f.[PaintId] IS NOT NULL OR i.[PaintId] IS NOT NULL;
END
