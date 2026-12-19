-- Soft-deletes paints (Admin). Takes a JSON array of paint ids, e.g. [12, 40]; a paint already deleted, or with no
-- such id, is not deleted. Answers twice: first the ids that were deleted now, then the requested ids that were not
-- (unknown or already deleted). The rows stay, so the paints can be purged later; every list reads through
-- vw_ActivePaints or fn_FilteredPaints and so never shows them. Their bottles keep their barcodes, so those stay taken.
CREATE OR ALTER PROCEDURE [dbo].[sp_DeletePaints] @PaintIdsJson NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT DISTINCT CAST([value] AS INT) AS [Id]
    INTO #Requested
    FROM OPENJSON(@PaintIdsJson);

    CREATE TABLE #Deleted ([Id] INT PRIMARY KEY);

    UPDATE [dbo].[Paints]
    SET [IsDeleted] = 1, [UpdatedAt] = GETUTCDATE()
    OUTPUT inserted.[Id] INTO #Deleted ([Id])
    WHERE [Id] IN (SELECT [Id] FROM #Requested) AND [IsDeleted] = 0;

    SELECT [Id] FROM #Deleted ORDER BY [Id];
    SELECT r.[Id] FROM #Requested r WHERE NOT EXISTS (SELECT 1 FROM #Deleted d WHERE d.[Id] = r.[Id]) ORDER BY r.[Id];
END
