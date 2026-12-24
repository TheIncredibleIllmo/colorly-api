-- First result: the bottles a paint is sold in, smallest first; a bottle of unknown size comes first.
-- Second result: the other barcodes its bottles have carried (see PaintOtherBarcodes).
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaintPackages] @PaintId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [VolumeMl], [PackageCode], [Barcode], [BarcodeDerived]
    FROM [dbo].[PaintPackages]
    WHERE [PaintId] = @PaintId
    ORDER BY [VolumeMl], [Id];

    SELECT [Barcode] FROM [dbo].[PaintOtherBarcodes] WHERE [PaintId] = @PaintId ORDER BY [Barcode];
END
