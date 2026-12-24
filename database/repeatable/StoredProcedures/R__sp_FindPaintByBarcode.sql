-- The paint that has, or once had, a bottle with this barcode, and which bottle it is (size and printed code).
CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintByBarcode] @Barcode NVARCHAR(14), @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (1) p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory], ISNULL(i.[Quantity], 0) AS [Quantity],
           x.[VolumeMl] AS [MatchedVolumeMl], x.[PackageCode] AS [MatchedPackageCode]
    FROM (
        SELECT [PaintId], [VolumeMl], [PackageCode], 0 AS [Other] FROM [dbo].[PaintPackages] WHERE [Barcode] = @Barcode
        UNION ALL
        SELECT [PaintId], [VolumeMl], NULL, 1 FROM [dbo].[PaintOtherBarcodes] WHERE [Barcode] = @Barcode
    ) x
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = x.[PaintId]
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    ORDER BY x.[Other];
END
