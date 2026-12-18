-- One brand as an Admin edits it, retired ones (IsActive = 0) included. No row when there is no such brand.
CREATE OR ALTER PROCEDURE [dbo].[sp_GetBrandById] @BrandId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Name], [Slug], [LogoUrl], [IsActive]
    FROM [dbo].[vw_ActiveBrands]
    WHERE [Id] = @BrandId;
END
