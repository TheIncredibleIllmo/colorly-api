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
    -- Two lookups, each on its own index; asked as one "code or bottle code" they read the whole catalog.
    WITH bottle AS (
        SELECT pk.[PaintId], pk.[VolumeMl], pk.[PackageCode]
        FROM @Codes c JOIN [dbo].[PaintPackages] pk ON pk.[PackageCodeNormalized] = c.[Code]
    ), found AS (
        SELECT [PaintId], [VolumeMl], [PackageCode] FROM bottle
        UNION
        SELECT p.[Id], NULL, NULL
        FROM @Codes c JOIN [dbo].[Paints] p ON p.[BrandCodeNormalized] = c.[Code]
        WHERE NOT EXISTS (SELECT 1 FROM bottle WHERE bottle.[PaintId] = p.[Id])
    )
    SELECT TOP (10) p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory], ISNULL(i.[Quantity], 0) AS [Quantity],
           found.[VolumeMl] AS [MatchedVolumeMl], found.[PackageCode] AS [MatchedPackageCode]
    FROM found
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = found.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE @BrandId IS NULL OR p.[BrandId] = @BrandId
    ORDER BY CASE WHEN p.[BrandId] = @PreferredBrandId THEN 0 ELSE 1 END, b.[Name], p.[Name], found.[VolumeMl];
END
