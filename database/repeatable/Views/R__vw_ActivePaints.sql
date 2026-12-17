CREATE OR ALTER VIEW [dbo].[vw_ActivePaints] AS
SELECT * FROM [dbo].[Paints] WHERE [IsDeleted] = 0;
