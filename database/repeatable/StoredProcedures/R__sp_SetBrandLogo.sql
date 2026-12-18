-- The address of a brand's logo, after the API stored a new one. Returns how many brands changed: 0 when there is no such brand.
CREATE OR ALTER PROCEDURE [dbo].[sp_SetBrandLogo]
    @BrandId INT,
    @LogoUrl NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[Brands] SET [LogoUrl] = @LogoUrl WHERE [Id] = @BrandId AND [IsDeleted] = 0;
    SELECT @@ROWCOUNT AS [Updated];
END
