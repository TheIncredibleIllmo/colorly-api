-- A bottle can carry a different barcode depending on when it was made: Citadel has printed at least four on the same paint
-- and size over the years. PaintPackages.Barcode is the one the catalog shows; the others a bottle has carried live here, and
-- a scan finds the paint by any of them. One barcode belongs to one paint: the procedures that write either table check both.
-- No rollback script: the table is additive, and the dropped procedures come back with their files.
CREATE TABLE [dbo].[PaintOtherBarcodes] (
    [Barcode] NVARCHAR(14) NOT NULL CONSTRAINT [PK_PaintOtherBarcodes] PRIMARY KEY, -- normalized to EAN-13 (or EAN-8) by the API
    [PaintId] INT NOT NULL,
    [VolumeMl] DECIMAL(6,1) NULL,   -- which size it was printed on; NULL when not known
    [ImportId] INT NULL,            -- the catalog import that added it, so that import can be undone
    [AddedAt] DATETIME2 NOT NULL CONSTRAINT [DF_OtherBarcode_AddedAt] DEFAULT GETUTCDATE(),
    CONSTRAINT [FK_OtherBarcodePaint] FOREIGN KEY ([PaintId]) REFERENCES [dbo].[Paints]([Id]),
    CONSTRAINT [FK_OtherBarcodeImport] FOREIGN KEY ([ImportId]) REFERENCES [dbo].[CatalogImports]([Id]),
    INDEX [IX_OtherBarcodes_Paint] ([PaintId])
);
GO

-- Comparing colors moved to the API (see CatalogColors.cs), which holds the catalog's colors in memory.
DROP PROCEDURE IF EXISTS [dbo].[sp_FindEquivalentPaints];
DROP PROCEDURE IF EXISTS [dbo].[sp_FindPaintsNearLab];
DROP FUNCTION IF EXISTS [dbo].[fn_DeltaE2000];
