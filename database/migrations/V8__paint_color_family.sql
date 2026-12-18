-- The color family a painter would call a paint (Red, Blue, Brown, ...), worked out from its LAB color so the
-- Explore filter needs no hand-tagging and an imported paint is classified at once. It is a guide, not a measurement:
-- the bands below are rough, and a paint near a border can land on either side.
--   Low chroma (< 10): White (L >= 80), Black (L <= 25), otherwise Grey.
--   Otherwise by hue angle (0-360, a+ = 0 degrees, b+ = 90):
--     345-48 Red (Pink when light, L >= 70)   48-82 Orange (Pink when light and muted, Brown when muted or dark)
--     82-100 Yellow (Brown when dark)   100-115 Yellow (Green when not light)   115-185 Green   185-312 Blue   312-345 Purple
ALTER TABLE [dbo].[Paints] ADD [ColorFamily] AS (CAST(
    CASE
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

-- Explore opens a brand and then one of its categories: both are read by (BrandId, Category).
CREATE INDEX [idx_brand_category] ON [dbo].[Paints] ([BrandId], [Category]);
GO

-- A SELECT * view keeps the old column list until refreshed. On a new database it doesn't exist yet.
IF OBJECT_ID(N'[dbo].[vw_ActivePaints]', N'V') IS NOT NULL
    EXEC sp_refreshview N'[dbo].[vw_ActivePaints]';
