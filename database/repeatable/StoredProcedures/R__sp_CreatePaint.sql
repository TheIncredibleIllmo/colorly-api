-- Admin "create paint". Unlike sp_UpsertPaint (CSV import), it never overwrites an existing paint.
-- @Packages: the paint's bottles (size, printed code, barcode); may be empty.
-- Returns one row: Outcome (Ok, BrandNotFound, DuplicateBrandCode, DuplicateBarcode, DuplicateName) and PaintId.
CREATE OR ALTER PROCEDURE [dbo].[sp_CreatePaint]
    @BrandId INT,
    @Name NVARCHAR(64),
    @NameEs NVARCHAR(64) = NULL,
    @RgbR SMALLINT = NULL, @RgbG SMALLINT = NULL, @RgbB SMALLINT = NULL,   -- all three, or none for a paint with no color
    @HexCode NVARCHAR(8) = NULL,
    @BrandCode NVARCHAR(32) = NULL,
    @Packages [dbo].[PaintPackageTableType] READONLY,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @Id INT, @Outcome NVARCHAR(32) = N'Ok';
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    BEGIN TRANSACTION;

    BEGIN TRY
        IF NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActiveBrands] WHERE [Id] = @BrandId)
            SET @Outcome = N'BrandNotFound';
        ELSE IF @Code IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [BrandCodeNormalized] = @Code)
            SET @Outcome = N'DuplicateBrandCode';
        ELSE IF EXISTS (SELECT 1 FROM [dbo].[PaintPackages] pk WITH (UPDLOCK, HOLDLOCK)
                JOIN @Packages t ON t.[Barcode] = pk.[Barcode])
            SET @Outcome = N'DuplicateBarcode';
        ELSE IF @Code IS NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [Name] = @Name AND ISNULL([Category], N'') = ISNULL(@Category, N'') AND [IsDeleted] = 0)
            SET @Outcome = N'DuplicateName';
        ELSE
        BEGIN
            INSERT INTO [dbo].[Paints] ([BrandId], [Name], [NameEs], [RgbR], [RgbG], [RgbB], [LabL], [LabA], [LabB],
                                        [HexCode], [BrandCode], [Category], [Finish], [ReleasedYear])
            SELECT @BrandId, @Name, @NameEs, @RgbR, @RgbG, @RgbB, lab.[L], lab.[A], lab.[B],
                   @HexCode, @BrandCode, @Category, @Finish, @ReleasedYear
            FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB) AS lab;
            SET @Id = SCOPE_IDENTITY();

            INSERT INTO [dbo].[PaintPackages] ([PaintId], [VolumeMl], [PackageCode], [Barcode])
            SELECT @Id, [VolumeMl], [PackageCode], [Barcode] FROM @Packages;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Outcome AS [Outcome], @Id AS [PaintId];
END
