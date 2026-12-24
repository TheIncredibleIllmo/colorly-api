-- The stored name of a photo of one of the user's projects; no row when it is not theirs or does not exist.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetProjectPhoto] @PhotoId INT, @ProjectId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT ph.[BlobName]
    FROM [dbo].[ProjectPhotos] ph
    JOIN [dbo].[vw_ActiveProjects] pr ON pr.[Id] = ph.[ProjectId] AND pr.[UserId] = @UserId
    WHERE ph.[Id] = @PhotoId AND ph.[ProjectId] = @ProjectId;
END
