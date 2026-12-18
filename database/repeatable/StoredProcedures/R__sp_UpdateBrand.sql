-- Admin edits a brand: name, slug, logo address and whether it is offered for new paints and recipe conversion.
-- Returns Outcome 'Ok' | 'NotFound' | 'NameTaken' | 'SlugTaken' and the BrandId; then, when the name changed, the ids
-- of the brand's paints, so the API can update their search documents (each carries the brand name).
CREATE OR ALTER PROCEDURE [dbo].[sp_UpdateBrand]
    @BrandId INT,
    @Name NVARCHAR(64),
    @Slug NVARCHAR(64),
    @LogoUrl NVARCHAR(256) = NULL,
    @IsActive BIT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @OldName NVARCHAR(64) = (SELECT [Name] FROM [dbo].[vw_ActiveBrands] WHERE [Id] = @BrandId);
    DECLARE @Outcome VARCHAR(16) =
        CASE
            WHEN @OldName IS NULL THEN 'NotFound'
            WHEN EXISTS (SELECT 1 FROM [dbo].[Brands] WHERE [Name] = @Name AND [Id] <> @BrandId) THEN 'NameTaken'
            WHEN EXISTS (SELECT 1 FROM [dbo].[Brands] WHERE [Slug] = @Slug AND [Id] <> @BrandId) THEN 'SlugTaken'
            ELSE 'Ok'
        END;

    IF @Outcome = 'Ok'
        UPDATE [dbo].[Brands]
        SET [Name] = @Name, [Slug] = @Slug, [LogoUrl] = @LogoUrl, [IsActive] = @IsActive
        WHERE [Id] = @BrandId;

    SELECT @Outcome AS [Outcome], @BrandId AS [BrandId];

    SELECT [Id] FROM [dbo].[vw_ActivePaints]
    WHERE @Outcome = 'Ok' AND [BrandId] = @BrandId AND @OldName <> @Name COLLATE Latin1_General_BIN2;
END
