-- No per-brand rules: tokens that aren't product codes (volumes, lot numbers) simply match nothing.
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintsByBrandCode]
    @Codes [dbo].[CodeListTableType] READONLY,   -- normalized: upper case, no spaces/dots/dashes
    @BrandId INT = NULL,                         -- manual entry: the chosen brand; OCR: NULL
    @PreferredBrandId INT = NULL,                -- OCR: a brand whose name appeared in the text ranks first
    @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (10) p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    JOIN @Codes c ON c.[Code] = p.[BrandCodeNormalized]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE @BrandId IS NULL OR p.[BrandId] = @BrandId
    ORDER BY CASE WHEN p.[BrandId] = @PreferredBrandId THEN 0 ELSE 1 END, b.[Name], p.[Name];
END
