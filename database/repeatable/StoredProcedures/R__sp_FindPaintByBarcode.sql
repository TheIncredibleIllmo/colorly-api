-- The paint that has a bottle with this barcode, and which bottle it is (size and printed code).
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintByBarcode] @Barcode NVARCHAR(14), @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory], ISNULL(i.[Quantity], 0) AS [Quantity],
           pk.[VolumeMl] AS [MatchedVolumeMl], pk.[PackageCode] AS [MatchedPackageCode]
    FROM [dbo].[PaintPackages] pk
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = pk.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE pk.[Barcode] = @Barcode;
END
