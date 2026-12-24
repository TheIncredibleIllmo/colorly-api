-- Replaces the colors picked on a photo of one of the user's projects. @Outcome: 0 saved, 1 no such photo, 3 a color names a
-- paint that is not in the catalog (the same numbers as sp_SaveProject). A paint already chosen for this photo is accepted
-- after it leaves the catalog, so the other colors can still be changed.
CREATE OR ALTER PROCEDURE [dbo].[sp_SaveProjectPhotoColors]
    @PhotoId INT,
    @ProjectId INT,
    @UserId NVARCHAR(450),
    @Colors [dbo].[ProjectPhotoColorTableType] READONLY,
    @Outcome INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    SET @Outcome = CASE
        WHEN NOT EXISTS (SELECT 1 FROM [dbo].[ProjectPhotos] ph
                         JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = ph.[ProjectId] AND pr.[UserId] = @UserId
                         WHERE ph.[Id] = @PhotoId AND ph.[ProjectId] = @ProjectId) THEN 1
        WHEN EXISTS (SELECT 1 FROM @Colors c WHERE c.[PaintId] IS NOT NULL
                     AND NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActivePaints] p WHERE p.[Id] = c.[PaintId])
                     AND NOT EXISTS (SELECT 1 FROM [dbo].[ProjectPhotoColors] o WHERE o.[PhotoId] = @PhotoId AND o.[PaintId] = c.[PaintId])) THEN 3
        ELSE 0 END;
    IF @Outcome <> 0
        RETURN;

    BEGIN TRANSACTION;
    DELETE FROM [dbo].[ProjectPhotoColors] WHERE [PhotoId] = @PhotoId;
    INSERT INTO [dbo].[ProjectPhotoColors] ([PhotoId], [Order], [X], [Y], [HexCode], [PaintId])
    SELECT @PhotoId, [Order], [X], [Y], [HexCode], [PaintId] FROM @Colors;
    COMMIT TRANSACTION;
END
