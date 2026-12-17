-- Admin "create paint". Unlike sp_UpsertPaint (CSV import), it never overwrites an existing paint.
-- Returns one row: Outcome (Ok, BrandNotFound, DuplicateBrandCode, DuplicateBarcode, DuplicateName) and PaintId.
CREATE OR ALTER PROCEDURE [dbo].[sp_CreatePaint]
    @BrandId INT,
    @Name NVARCHAR(64),
    @RgbR SMALLINT, @RgbG SMALLINT, @RgbB SMALLINT,
    @HexCode NVARCHAR(8),
    @BrandCode NVARCHAR(32) = NULL,
    @Barcode NVARCHAR(14) = NULL,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Id INT, @Outcome NVARCHAR(32) = N'Ok';
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    BEGIN TRANSACTION;

    BEGIN TRY
        IF NOT EXISTS (SELECT 1 FROM [dbo].[vw_ActiveBrands] WHERE [Id] = @BrandId)
            SET @Outcome = N'BrandNotFound';
        ELSE IF @Code IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [BrandCodeNormalized] = @Code)
            SET @Outcome = N'DuplicateBrandCode';
        ELSE IF @Barcode IS NOT NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Barcode] = @Barcode)
            SET @Outcome = N'DuplicateBarcode';
        ELSE IF @Code IS NULL AND EXISTS (SELECT 1 FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
                WHERE [BrandId] = @BrandId AND [Name] = @Name AND ISNULL([Category], N'') = ISNULL(@Category, N'') AND [IsDeleted] = 0)
            SET @Outcome = N'DuplicateName';
        ELSE
        BEGIN
            INSERT INTO [dbo].[Paints] ([BrandId], [Name], [RgbR], [RgbG], [RgbB], [LabL], [LabA], [LabB],
                                        [HexCode], [BrandCode], [Barcode], [Category], [Finish], [ReleasedYear])
            SELECT @BrandId, @Name, @RgbR, @RgbG, @RgbB, lab.[L], lab.[A], lab.[B],
                   @HexCode, @BrandCode, @Barcode, @Category, @Finish, @ReleasedYear
            FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB) AS lab;
            SET @Id = SCOPE_IDENTITY();
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Outcome AS [Outcome], @Id AS [PaintId];
END
