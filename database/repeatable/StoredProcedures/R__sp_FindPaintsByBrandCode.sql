-- No per-brand rules: tokens that aren't product codes (volumes, lot numbers) simply match nothing.
-- A code matches the paint's own BrandCode, or the code printed on one of its bottles (Vallejo's 60 ml primer says
-- 73.602, the paint is 70.602). A bottle that matched says so in MatchedVolumeMl and MatchedPackageCode.
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintsByBrandCode]
    @Codes [dbo].[CodeListTableType] READONLY,   -- normalized: upper case, no spaces/dots/dashes
    @BrandId INT = NULL,                         -- manual entry: the chosen brand; OCR: NULL
    @PreferredBrandId INT = NULL,                -- OCR: a brand whose name appeared in the text ranks first
    @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (10) p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory], ISNULL(i.[Quantity], 0) AS [Quantity],
           pk.[VolumeMl] AS [MatchedVolumeMl], pk.[PackageCode] AS [MatchedPackageCode]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[PaintPackages] pk ON pk.[PaintId] = p.[Id]
        AND pk.[PackageCodeNormalized] IN (SELECT [Code] FROM @Codes)
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE (p.[BrandCodeNormalized] IN (SELECT [Code] FROM @Codes) OR pk.[Id] IS NOT NULL)
      AND (@BrandId IS NULL OR p.[BrandId] = @BrandId)
    ORDER BY CASE WHEN p.[BrandId] = @PreferredBrandId THEN 0 ELSE 1 END, b.[Name], p.[Name], pk.[VolumeMl];
END
