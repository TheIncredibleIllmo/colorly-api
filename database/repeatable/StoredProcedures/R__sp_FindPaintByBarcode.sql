CREATE OR ALTER PROCEDURE [dbo].[sp_FindPaintByBarcode] @Barcode NVARCHAR(14), @UserId NVARCHAR(450) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.*, b.[Name] AS [Brand],
           CAST(CASE WHEN i.[PaintId] IS NULL THEN 0 ELSE 1 END AS BIT) AS [IsInInventory]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[PaintId] = p.[Id] AND i.[UserId] = @UserId
    WHERE p.[Barcode] = @Barcode;
END
