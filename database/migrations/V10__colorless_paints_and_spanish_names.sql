-- Two changes the Vallejo catalog needs.
--
-- 1. A paint may have no color. Varnishes, mediums and thinners are clear: the catalog lists them with no swatch.
--    Their color columns become NULL (RGB, LAB, hex) instead of a made-up color, so they never match a camera color,
--    never show up as an equivalent, and have no color family. Everything else about them (code, name, barcode,
--    bottles) works as for any paint.
-- 2. A Spanish name. Vallejo's charts give most paints a Spanish name next to the English one. Name stays the English
--    name; NameEs is optional.
--
-- SQL Server will not change a column that an index or a computed column uses, so those are dropped first and made
-- again below with the same definitions. ColorFamily is the one that changes: NULL when there is no color.
DROP INDEX [idx_lab_space] ON [dbo].[Paints];
DROP INDEX [idx_rgb] ON [dbo].[Paints];
ALTER TABLE [dbo].[Paints] DROP COLUMN [ColorFamily];
GO

ALTER TABLE [dbo].[Paints] ALTER COLUMN [RgbR] SMALLINT NULL;
ALTER TABLE [dbo].[Paints] ALTER COLUMN [RgbG] SMALLINT NULL;
ALTER TABLE [dbo].[Paints] ALTER COLUMN [RgbB] SMALLINT NULL;
ALTER TABLE [dbo].[Paints] ALTER COLUMN [LabL] DECIMAL(5,2) NULL;
ALTER TABLE [dbo].[Paints] ALTER COLUMN [LabA] DECIMAL(5,2) NULL;
ALTER TABLE [dbo].[Paints] ALTER COLUMN [LabB] DECIMAL(5,2) NULL;
ALTER TABLE [dbo].[Paints] ALTER COLUMN [HexCode] NVARCHAR(8) NULL;
ALTER TABLE [dbo].[Paints] ADD [NameEs] NVARCHAR(64) NULL;
GO

ALTER TABLE [dbo].[Paints] ADD [ColorFamily] AS (CAST(
    CASE
        WHEN [LabL] IS NULL OR [LabA] IS NULL OR [LabB] IS NULL THEN NULL
        WHEN SQRT(CAST([LabA] AS FLOAT) * [LabA] + CAST([LabB] AS FLOAT) * [LabB]) < 10
            THEN CASE WHEN [LabL] >= 80 THEN N'White' WHEN [LabL] <= 25 THEN N'Black' ELSE N'Grey' END
        WHEN 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) >= 345
          OR 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) < 48
            THEN CASE WHEN [LabL] >= 70 THEN N'Pink' ELSE N'Red' END
        WHEN 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) < 82
            THEN CASE WHEN SQRT(CAST([LabA] AS FLOAT) * [LabA] + CAST([LabB] AS FLOAT) * [LabB]) < 35 AND [LabL] >= 70 THEN N'Pink'
                      WHEN SQRT(CAST([LabA] AS FLOAT) * [LabA] + CAST([LabB] AS FLOAT) * [LabB]) >= 35 AND [LabL] >= 50 THEN N'Orange'
                      ELSE N'Brown' END
        WHEN 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) < 100
            THEN CASE WHEN [LabL] >= 62 THEN N'Yellow' ELSE N'Brown' END
        WHEN 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) < 115
            THEN CASE WHEN [LabL] >= 70 THEN N'Yellow' ELSE N'Green' END
        WHEN 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) < 185 THEN N'Green'
        WHEN 180.0 + DEGREES(ATN2(-CAST([LabB] AS FLOAT), -CAST([LabA] AS FLOAT))) < 312 THEN N'Blue'
        ELSE N'Purple'
    END AS NVARCHAR(16))) PERSISTED;
GO

CREATE CLUSTERED INDEX [idx_lab_space] ON [dbo].[Paints] ([LabL], [LabA], [LabB]);
CREATE INDEX [idx_rgb] ON [dbo].[Paints] ([RgbR], [RgbG], [RgbB]);
GO

-- A SELECT * view keeps the old column list until refreshed. On a new database it doesn't exist yet.
IF OBJECT_ID(N'[dbo].[vw_ActivePaints]', N'V') IS NOT NULL
    EXEC sp_refreshview N'[dbo].[vw_ActivePaints]';
