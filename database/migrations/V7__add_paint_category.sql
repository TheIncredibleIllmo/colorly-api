-- The range a brand sells a paint in: Vallejo's Model Color, Game Color, Xpress Color and Inks; Citadel's Base,
-- Layer and Shade. Free text per brand, optional. Not the same as Finish (matt, metallic, ...).
ALTER TABLE [dbo].[Paints] ADD [Category] NVARCHAR(64) NULL;
GO

-- A SELECT * view keeps the old column list until refreshed. On a new database it doesn't exist yet.
IF OBJECT_ID(N'[dbo].[vw_ActivePaints]', N'V') IS NOT NULL
    EXEC sp_refreshview N'[dbo].[vw_ActivePaints]';
