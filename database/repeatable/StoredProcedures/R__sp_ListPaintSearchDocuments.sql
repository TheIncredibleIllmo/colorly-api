-- What the search index holds for each active paint. @PaintIds is a comma-separated list; NULL means every active paint.
-- A paint that is not returned (removed, or its brand is) is a paint the index must not hold; the caller deletes it.
-- Bottles' printed codes are returned in one column, separated by CHAR(31), so a code can contain any visible character.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListPaintSearchDocuments] @PaintIds NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.[Id], p.[BrandId], b.[Name] AS [Brand], p.[Name], p.[NameEs], p.[BrandCode], p.[BrandCodeNormalized],
           p.[Category],
           (SELECT STRING_AGG(CAST(k.[PackageCode] AS NVARCHAR(MAX)), NCHAR(31))
            FROM [dbo].[PaintPackages] k
            WHERE k.[PaintId] = p.[Id] AND k.[PackageCode] IS NOT NULL) AS [PackageCodes]
    FROM [dbo].[vw_ActivePaints] p
    JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
    WHERE @PaintIds IS NULL
       OR p.[Id] IN (SELECT CAST([value] AS INT) FROM STRING_SPLIT(@PaintIds, N',') WHERE [value] <> N'')
    ORDER BY p.[Id];
END
