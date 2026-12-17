-- Room for recipe names that spell out brand and range names, still bounded.
ALTER TABLE [dbo].[PaintRecipes] ALTER COLUMN [Name] NVARCHAR(128) NOT NULL;
ALTER TABLE [dbo].[PaintRecipes] ALTER COLUMN [Description] NVARCHAR(1024) NULL;

-- A SELECT * view keeps the old column sizes until refreshed. On a new database it doesn't exist yet.
IF OBJECT_ID(N'[dbo].[vw_ActiveRecipes]', N'V') IS NOT NULL
    EXEC sp_refreshview N'[dbo].[vw_ActiveRecipes]';
