-- Every active paint that has a color, with the few columns a color match shows. The API keeps the answer in memory and does
-- the comparing itself (CatalogColors.cs): comparing in SQL cost the smallest Azure database most of a second for each color.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaintColors]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.[Id], p.[BrandId], b.[Name] AS [Brand], p.[Category], p.[Name], p.[HexCode], p.[IsDiscontinued],
           p.[RgbR], p.[RgbG], p.[RgbB],
           CAST(p.[LabL] AS FLOAT) AS [L], CAST(p.[LabA] AS FLOAT) AS [A], CAST(p.[LabB] AS FLOAT) AS [B]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE p.[LabL] IS NOT NULL;
END
