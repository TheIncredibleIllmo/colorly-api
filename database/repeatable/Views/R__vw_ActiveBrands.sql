CREATE OR ALTER VIEW [dbo].[vw_ActiveBrands] AS
SELECT * FROM [dbo].[Brands] WHERE [IsDeleted] = 0;
