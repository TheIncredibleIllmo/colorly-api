-- Admin adds a brand. Name and slug are unique (case-insensitive, like the table's collation).
-- Returns Outcome 'Ok' | 'NameTaken' | 'SlugTaken', and the new BrandId when Ok.
CREATE OR ALTER PROCEDURE [dbo].[sp_CreateBrand]
    @Name NVARCHAR(64),
    @Slug NVARCHAR(64),
    @LogoUrl NVARCHAR(256) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM [dbo].[Brands] WHERE [Name] = @Name)
    BEGIN
        SELECT 'NameTaken' AS [Outcome], CAST(NULL AS INT) AS [BrandId];
        RETURN;
    END
    IF EXISTS (SELECT 1 FROM [dbo].[Brands] WHERE [Slug] = @Slug)
    BEGIN
        SELECT 'SlugTaken' AS [Outcome], CAST(NULL AS INT) AS [BrandId];
        RETURN;
    END

    INSERT INTO [dbo].[Brands] ([Name], [Slug], [LogoUrl]) VALUES (@Name, @Slug, @LogoUrl);
    SELECT 'Ok' AS [Outcome], CAST(SCOPE_IDENTITY() AS INT) AS [BrandId];
END
