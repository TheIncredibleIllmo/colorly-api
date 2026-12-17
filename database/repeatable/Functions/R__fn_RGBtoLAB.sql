CREATE OR ALTER FUNCTION [dbo].[fn_RGBtoLAB] (@R INT, @G INT, @B INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    WITH lin AS (       -- undo the sRGB gamma curve
        SELECT
            CASE WHEN @R / 255.0E0 <= 0.04045 THEN @R / 255.0E0 / 12.92E0 ELSE POWER((@R / 255.0E0 + 0.055E0) / 1.055E0, 2.4E0) END AS r,
            CASE WHEN @G / 255.0E0 <= 0.04045 THEN @G / 255.0E0 / 12.92E0 ELSE POWER((@G / 255.0E0 + 0.055E0) / 1.055E0, 2.4E0) END AS g,
            CASE WHEN @B / 255.0E0 <= 0.04045 THEN @B / 255.0E0 / 12.92E0 ELSE POWER((@B / 255.0E0 + 0.055E0) / 1.055E0, 2.4E0) END AS b
    ),
    xyz AS (            -- linear RGB to XYZ, divided by the D65 white point
        SELECT
            (0.4124564E0 * r + 0.3575761E0 * g + 0.1804375E0 * b) / 0.95047E0 AS x,
            (0.2126729E0 * r + 0.7151522E0 * g + 0.0721750E0 * b)             AS y,
            (0.0193339E0 * r + 0.1191920E0 * g + 0.9503041E0 * b) / 1.08883E0 AS z
        FROM lin
    ),
    f AS (
        SELECT
            CASE WHEN x > 0.008856E0 THEN POWER(x, 1.0E0 / 3) ELSE 7.787E0 * x + 16.0E0 / 116 END AS fx,
            CASE WHEN y > 0.008856E0 THEN POWER(y, 1.0E0 / 3) ELSE 7.787E0 * y + 16.0E0 / 116 END AS fy,
            CASE WHEN z > 0.008856E0 THEN POWER(z, 1.0E0 / 3) ELSE 7.787E0 * z + 16.0E0 / 116 END AS fz
        FROM xyz
    )
    SELECT 116 * fy - 16 AS [L], 500 * (fx - fy) AS [A], 200 * (fy - fz) AS [B]
    FROM f;
