-- Deletes a photo of one of the user's projects, with its colors, and answers its stored name so the picture can go too.
-- No row when it is not theirs or does not exist.
CREATE OR ALTER PROCEDURE [dbo].[sp_DeleteProjectPhoto] @PhotoId INT, @ProjectId INT, @UserId NVARCHAR(450)
AS
BEGIN
    SET NOCOUNT ON;
    DELETE ph
    OUTPUT deleted.[BlobName]
    FROM [dbo].[ProjectPhotos] ph
    JOIN [dbo].[Projects] pr ON pr.[Id] = ph.[ProjectId] AND pr.[UserId] = @UserId AND pr.[IsDeleted] = 0
    WHERE ph.[Id] = @PhotoId AND ph.[ProjectId] = @ProjectId;
END
