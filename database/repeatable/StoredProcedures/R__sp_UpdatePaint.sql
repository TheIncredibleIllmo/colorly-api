-- Admin "edit paint": replaces every field, so a blank optional field clears the stored value, and @Packages
-- replaces the paint's bottles (an Admin saving a barcode confirms it: it is no longer "derived").
-- @OtherBarcodes (comma-separated, already normalized) replaces the other barcodes its bottles have carried; NULL leaves them.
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
    @OtherBarcodes NVARCHAR(MAX) = NULL,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @Outcome NVARCHAR(32) = N'Ok';
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    DECLARE @Barcodes TABLE ([Barcode] NVARCHAR(14) NOT NULL PRIMARY KEY, [Other] BIT NOT NULL); -- every barcode the paint will have
    INSERT INTO @Barcodes SELECT [Barcode], 0 FROM @Packages WHERE [Barcode] IS NOT NULL;
    INSERT INTO @Barcodes SELECT DISTINCT [value], 1 FROM STRING_SPLIT(@OtherBarcodes, N',')
    WHERE [value] <> N'' AND [value] NOT IN (SELECT [Barcode] FROM @Barcodes);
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
                JOIN @Barcodes t ON t.[Barcode] = pk.[Barcode] WHERE pk.[PaintId] <> @PaintId)
             OR EXISTS (SELECT 1 FROM [dbo].[PaintOtherBarcodes] o WITH (UPDLOCK, HOLDLOCK)
                JOIN @Barcodes t ON t.[Barcode] = o.[Barcode] WHERE o.[PaintId] <> @PaintId)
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

            -- One that is a bottle's own barcode now is no longer an "other" one.
            DELETE FROM [dbo].[PaintOtherBarcodes] WHERE [PaintId] = @PaintId AND (
                [Barcode] IN (SELECT [Barcode] FROM @Barcodes WHERE [Other] = 0)
                OR (@OtherBarcodes IS NOT NULL AND [Barcode] NOT IN (SELECT [Barcode] FROM @Barcodes)));
            INSERT INTO [dbo].[PaintOtherBarcodes] ([Barcode], [PaintId])
            SELECT [Barcode], @PaintId FROM @Barcodes
            WHERE [Other] = 1 AND [Barcode] NOT IN (SELECT [Barcode] FROM [dbo].[PaintOtherBarcodes] WHERE [PaintId] = @PaintId);
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Outcome AS [Outcome], @PaintId AS [PaintId];
END
