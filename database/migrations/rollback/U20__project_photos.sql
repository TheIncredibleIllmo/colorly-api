-- Undoes V20: the photos' rows and the colors picked on them are lost. The pictures stay in Blob Storage (container
-- project-photos): delete that container too.
-- Run by hand with `sqlcmd -I -b`, then deploy the API and the R__sp_*.sql files from before V20.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DROP PROCEDURE IF EXISTS [dbo].[sp_AddProjectPhoto];
DROP PROCEDURE IF EXISTS [dbo].[sp_GetProjectPhoto];
DROP PROCEDURE IF EXISTS [dbo].[sp_DeleteProjectPhoto];
DROP PROCEDURE IF EXISTS [dbo].[sp_SaveProjectPhotoColors];
DROP TYPE [dbo].[ProjectPhotoColorTableType];
DROP TABLE [dbo].[ProjectPhotoColors];
DROP TABLE [dbo].[ProjectPhotos];

DELETE FROM [dbo].[flyway_schema_history] WHERE [version] = N'20';
COMMIT TRANSACTION;
