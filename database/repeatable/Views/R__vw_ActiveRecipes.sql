CREATE OR ALTER VIEW [dbo].[vw_ActiveRecipes] AS
SELECT * FROM [dbo].[PaintRecipes] WHERE [IsDeleted] = 0;
