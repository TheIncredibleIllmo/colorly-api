-- Indexes that match how the catalog is read (reviewed on 2026-12-23 with the usage counts of the dev database).
-- Only indexes change, no data: no rollback script.

-- Paints was kept in order of color (LAB), for searches by color that the API now does in memory. Every read by id then took two
-- steps, and every other index carried a copy of the color. Keep the table in order of its id.
DROP INDEX [idx_lab_space] ON [dbo].[Paints];
CREATE UNIQUE CLUSTERED INDEX [cx_paint_id] ON [dbo].[Paints] ([Id]);
GO

-- Never used by any query.
DROP INDEX [idx_rgb] ON [dbo].[Paints];
GO

-- Explore's brand and category pages count and preview paints from this index alone.
CREATE INDEX [idx_brand_category] ON [dbo].[Paints] ([BrandId], [Category])
    INCLUDE ([IsDeleted], [Position], [BrandCodeNormalized], [Name], [HexCode])
    WITH (DROP_EXISTING = ON);
GO

-- "This paint's bottles": without it, showing one paint's barcode read every bottle in the catalog.
CREATE INDEX [idx_package_paint] ON [dbo].[PaintPackages] ([PaintId]) INCLUDE ([Barcode]);
