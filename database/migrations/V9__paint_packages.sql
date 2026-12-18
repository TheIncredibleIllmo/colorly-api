-- A paint (a color in a brand's range) can be sold in more than one bottle: most paints come in one size, but primers
-- and auxiliary products come in 17, 60 or 250 ml, each with its own barcode and often its own printed code (Vallejo's
-- Black Primer is 70.602 at 17 ml and 73.602 at 60 ml). The barcode therefore belongs to the bottle, not to the paint.
--   VolumeMl       how much the bottle holds; NULL when not known (rows moved here from Paints.Barcode)
--   PackageCode    the code printed on this bottle when it differs from the paint's BrandCode; found by code lookups too
--   Barcode        retail barcode, normalized to EAN-13 (or EAN-8) by the API; one barcode identifies one bottle
--   BarcodeDerived 1 when the barcode was computed by the catalog import (Vallejo's formula) and not read from a bottle
CREATE TABLE [dbo].[PaintPackages] (
    [Id] INT IDENTITY(1,1) PRIMARY KEY,
    [PaintId] INT NOT NULL,
    [VolumeMl] DECIMAL(6,1) NULL,
    [PackageCode] NVARCHAR(32) NULL,
    [PackageCodeNormalized] AS CAST(UPPER(REPLACE(REPLACE(REPLACE([PackageCode], ' ', ''), '.', ''), '-', '')) AS NVARCHAR(32)) PERSISTED,
    [Barcode] NVARCHAR(14) NULL,
    [BarcodeDerived] BIT NOT NULL CONSTRAINT [DF_PaintPackage_BarcodeDerived] DEFAULT 0,
    CONSTRAINT [FK_PaintPackagePaint] FOREIGN KEY ([PaintId]) REFERENCES [Paints]([Id]),
    CONSTRAINT [CK_PaintPackage_Volume] CHECK ([VolumeMl] IS NULL OR [VolumeMl] > 0)
    -- No ON DELETE CASCADE: paints are only ever soft-deleted, like for favorites and Existences.
);
GO

-- One barcode identifies one bottle, and a paint has one bottle per size. Filtered, so unknowns don't collide.
CREATE UNIQUE INDEX [ux_package_barcode] ON [dbo].[PaintPackages] ([Barcode]) WHERE [Barcode] IS NOT NULL;
CREATE UNIQUE INDEX [ux_package_paint_volume] ON [dbo].[PaintPackages] ([PaintId], [VolumeMl]) WHERE [VolumeMl] IS NOT NULL;
-- "Which paint is printed 73.602": the code lookup reads this next to Paints.BrandCodeNormalized.
CREATE INDEX [idx_package_code] ON [dbo].[PaintPackages] ([PackageCodeNormalized]) INCLUDE ([PaintId]);
GO

-- Every barcode stored so far moves to a bottle of unknown size, so no scan stops working.
INSERT INTO [dbo].[PaintPackages] ([PaintId], [Barcode])
SELECT [Id], [Barcode] FROM [dbo].[Paints] WHERE [Barcode] IS NOT NULL;
GO

DROP INDEX [ux_paint_barcode] ON [dbo].[Paints];
ALTER TABLE [dbo].[Paints] DROP COLUMN [Barcode];
GO

-- A SELECT * view keeps the old column list until refreshed. On a new database it doesn't exist yet.
IF OBJECT_ID(N'[dbo].[vw_ActivePaints]', N'V') IS NOT NULL
    EXEC sp_refreshview N'[dbo].[vw_ActivePaints]';
GO

-- The bottles an Admin enters for a paint (create and edit send the whole set).
CREATE TYPE [dbo].[PaintPackageTableType] AS TABLE (
    [VolumeMl] DECIMAL(6,1) NULL,
    [PackageCode] NVARCHAR(32) NULL,
    [Barcode] NVARCHAR(14) NULL
);
