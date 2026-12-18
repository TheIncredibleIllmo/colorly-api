-- Admin "edit paint": replaces every field, so a blank optional field clears the stored value, and @Packages
-- replaces the paint's bottles (an Admin saving a barcode confirms it: it is no longer "derived").
-- Returns one row: Outcome (Ok, PaintNotFound, BrandNotFound, DuplicateBrandCode, DuplicateBarcode, DuplicateName) and PaintId.
CREATE OR ALTER PROCEDURE [dbo].[sp_UpdatePaint]
    @PaintId INT,
    @BrandId INT,
    @Name NVARCHAR(64),
    @NameEs NVARCHAR(64) = NULL,
    @RgbR SMALLINT = NULL, @RgbG SMALLINT = NULL, @RgbB SMALLINT = NULL,   -- all three, or none for a paint with no color
    @HexCode NVARCHAR(8) = NULL,
    @IsDiscontinued BIT,
    @BrandCode NVARCHAR(32) = NULL,
    @Packages [dbo].[PaintPackageTableType] READONLY,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @Outcome NVARCHAR(32) = N'Ok';
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    BEGIN TRANSACTION;

    BEGIN TRY
        IF NOT EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = @PaintId AND [IsDeleted] = 0)
            SET @Outcome = N'PaintNotFound';
        ELSE IF NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActiveBrands] WHERE [Id] = @BrandId)
            SET @Outcome = N'BrandNotFound';
        ELSE IF @Code IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [BrandCodeNormalized] = @Code AND [Id] <> @PaintId)
            SET @Outcome = N'DuplicateBrandCode';
        ELSE IF EXISTS (SELECT 1 FROM [dbo].[PaintPackages] pk WITH (UPDLOCK, HOLDLOCK)
                JOIN @Packages t ON t.[Barcode] = pk.[Barcode] WHERE pk.[PaintId] <> @PaintId)
            SET @Outcome = N'DuplicateBarcode';
        ELSE IF @Code IS NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [Name] = @Name AND ISNULL([Category], N'') = ISNULL(@Category, N'') AND [IsDeleted] = 0 AND [Id] <> @PaintId)
            SET @Outcome = N'DuplicateName';
        ELSE
            UPDATE p
            SET [BrandId] = @BrandId, [Name] = @Name, [NameEs] = @NameEs, [RgbR] = @RgbR, [RgbG] = @RgbG, [RgbB] = @RgbB,
                [LabL] = lab.[L], [LabA] = lab.[A], [LabB] = lab.[B], [HexCode] = @HexCode,
                [BrandCode] = @BrandCode, [Category] = @Category, [Finish] = @Finish, [ReleasedYear] = @ReleasedYear,
                [IsDiscontinued] = @IsDiscontinued, [UpdatedAt] = GETUTCDATE()
            FROM [dbo].[Paints] AS p
            CROSS APPLY [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB) AS lab
            WHERE p.[Id] = @PaintId;

        IF @Outcome = N'Ok'
        BEGIN
            DELETE FROM [dbo].[PaintPackages] WHERE [PaintId] = @PaintId;
            INSERT INTO [dbo].[PaintPackages] ([PaintId], [VolumeMl], [PackageCode], [Barcode])
            SELECT @PaintId, [VolumeMl], [PackageCode], [Barcode] FROM @Packages;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Outcome AS [Outcome], @PaintId AS [PaintId];
END
