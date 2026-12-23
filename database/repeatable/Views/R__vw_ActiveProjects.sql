CREATE OR ALTER VIEW [dbo].[vw_ActiveProjects] AS
SELECT * FROM [dbo].[Projects] WHERE [IsDeleted] = 0;
