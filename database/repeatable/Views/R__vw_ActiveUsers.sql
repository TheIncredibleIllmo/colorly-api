CREATE OR ALTER VIEW [dbo].[vw_ActiveUsers] AS
SELECT * FROM [dbo].[Users] WHERE [IsDeleted] = 0;
