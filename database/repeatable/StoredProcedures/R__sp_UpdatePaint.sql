-- Admin "edit paint": replaces every field, so a blank optional field clears the stored value.
-- Returns one row: Outcome (Ok, PaintNotFound, BrandNotFound, DuplicateBrandCode, DuplicateBarcode, DuplicateName) and PaintId.
CREATE OR ALTER PROCEDURE [dbo].[sp_UpdatePaint]
    @PaintId INT,
    @BrandId INT,
    @Name NVARCHAR(64),
    @RgbR SMALLINT, @RgbG SMALLINT, @RgbB SMALLINT,
    @HexCode NVARCHAR(8),
    @IsDiscontinued BIT,
    @BrandCode NVARCHAR(32) = NULL,
    @Barcode NVARCHAR(14) = NULL,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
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
        ELSE IF @Barcode IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Barcode] = @Barcode AND [Id] <> @PaintId)
            SET @Outcome = N'DuplicateBarcode';
        ELSE IF @Code IS NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [Name] = @Name AND ISNULL([Category], N'') = ISNULL(@Category, N'') AND [IsDeleted] = 0 AND [Id] <> @PaintId)
            SET @Outcome = N'DuplicateName';
        ELSE
            UPDATE p
            SET [BrandId] = @BrandId, [Name] = @Name, [RgbR] = @RgbR, [RgbG] = @RgbG, [RgbB] = @RgbB,
                [LabL] = lab.[L], [LabA] = lab.[A], [LabB] = lab.[B], [HexCode] = @HexCode,
                [BrandCode] = @BrandCode, [Barcode] = @Barcode, [Category] = @Category, [Finish] = @Finish, [ReleasedYear] = @ReleasedYear,
                [IsDiscontinued] = @IsDiscontinued, [UpdatedAt] = GETUTCDATE()
            FROM [dbo].[Paints] AS p
            CROSS APPLY [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB) AS lab
            WHERE p.[Id] = @PaintId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Outcome AS [Outcome], @PaintId AS [PaintId];
END
