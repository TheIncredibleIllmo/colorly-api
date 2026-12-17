CREATE OR ALTER VIEW [dbo].[vw_TopPaintEquivalencies] AS
SELECT
    pe.[SourcePaintId],
    ep.[Id]   AS [EquivalentPaintId],
    ep.[Name] AS [EquivalentPaintName],
    b.[Name]  AS [EquivalentPaintBrand],
    pe.[DeltaE],
    -- Same linear ΔE→confidence mapping MatchColor.cs uses for camera color-match results
    -- (see backend-architecture.md) — one formula, not two, so "94% match" means the same
    -- thing whether it came from a camera capture or an equivalencies lookup.
    CAST(ROUND(100 - (pe.[DeltaE] * 10.0), 0) AS INT) AS [ConfidencePercent],
    ROW_NUMBER() OVER (PARTITION BY pe.[SourcePaintId] ORDER BY pe.[DeltaE] ASC) AS [Rank]
FROM [dbo].[PaintEquivalencies] pe
JOIN [dbo].[vw_ActivePaints] ep ON ep.[Id] = pe.[EquivalentPaintId]
JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = ep.[BrandId];
