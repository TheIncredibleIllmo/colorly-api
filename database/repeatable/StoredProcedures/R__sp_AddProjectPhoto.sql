-- Adds a photo to one of the user's projects. @Outcome: 0 added (its id in @PhotoId), 1 no such project, 2 the project already
-- has @MaxRows photos.
CREATE OR ALTER PROCEDURE [dbo].[sp_AddProjectPhoto]
    @ProjectId INT,
    @UserId NVARCHAR(450),
    @BlobName CHAR(32),
    @Width SMALLINT,
    @Height SMALLINT,
    @MaxRows INT,
    @PhotoId INT OUTPUT,
    @Outcome INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @PhotoId = NULL;
    SET @Outcome = CASE
        WHEN NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActiveProjects] WHERE [Id] = @ProjectId AND [UserId] = @UserId) THEN 1
        WHEN (SELECT COUNT(*) FROM [dbo].[ProjectPhotos] WHERE [ProjectId] = @ProjectId) >= @MaxRows THEN 2
        ELSE 0 END;
    IF @Outcome <> 0
        RETURN;

    INSERT INTO [dbo].[ProjectPhotos] ([ProjectId], [BlobName], [Width], [Height]) VALUES (@ProjectId, @BlobName, @Width, @Height);
    SET @PhotoId = SCOPE_IDENTITY();
END
