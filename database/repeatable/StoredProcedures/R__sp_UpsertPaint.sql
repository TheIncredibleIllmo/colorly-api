-- Matches on brand + normalized brand code when there is a code, else brand + category + name.
-- A line without a category only matches paints without one. A line without a color leaves a stored color alone.
-- One line describes at most one bottle (@VolumeMl, @PackageCode, @Barcode). It updates the paint's bottle with that
-- barcode, else with that size, else the one of unknown size, and adds one when none fits; the paint's other bottles
-- stay. @BarcodeDerived = 1 marks a barcode the import computed: it only fills a bottle that has none, and is dropped
-- when another paint already has it. A blank value never erases a stored one.
CREATE OR ALTER PROCEDURE [dbo].[sp_UpsertPaint]
    @BrandId INT,
    @Name NVARCHAR(64),
    @NameEs NVARCHAR(64) = NULL,
    @RgbR SMALLINT = NULL, @RgbG SMALLINT = NULL, @RgbB SMALLINT = NULL,     -- all three, or none for a paint with no color
    @HexCode NVARCHAR(8) = NULL,
    @L DECIMAL(5,2) = NULL, @A DECIMAL(5,2) = NULL, @B DECIMAL(5,2) = NULL,  -- computed from RGB when left out
    @BrandCode NVARCHAR(32) = NULL,
    @VolumeMl DECIMAL(6,1) = NULL,
    @PackageCode NVARCHAR(32) = NULL,
    @Barcode NVARCHAR(14) = NULL,
    @BarcodeDerived BIT = 0,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- a client timeout or any error rolls the whole transaction back at once, never leaving it open
    DECLARE @Id INT;
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    IF @L IS NULL AND @RgbR IS NOT NULL
        SELECT @L = [L], @A = [A], @B = [B] FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB);

    BEGIN TRANSACTION;

    BEGIN TRY
        IF @Code IS NOT NULL
            SELECT @Id = [Id] FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
            WHERE [BrandId] = @BrandId AND [BrandCodeNormalized] = @Code;
        ELSE
            SELECT TOP (1) @Id = [Id] FROM [dbo].[Paints] WITH (UPDLOCK, HOLDLOCK)
            WHERE [BrandId] = @BrandId AND [Name] = @Name AND ISNULL([Category], N'') = ISNULL(@Category, N'')
            ORDER BY [IsDeleted], [Id];

        IF @Id IS NULL
        BEGIN
            INSERT INTO [dbo].[Paints] ([BrandId], [Name], [NameEs], [RgbR], [RgbG], [RgbB], [LabL], [LabA], [LabB],
                                        [HexCode], [BrandCode], [Category], [Finish], [ReleasedYear])
            VALUES (@BrandId, @Name, @NameEs, @RgbR, @RgbG, @RgbB, @L, @A, @B,
                    @HexCode, @BrandCode, @Category, @Finish, @ReleasedYear);
            SET @Id = SCOPE_IDENTITY();
        END
        ELSE
            -- IsDeleted = 0 restores a removed paint. A blank CSV cell never erases a stored value.
            UPDATE [dbo].[Paints]
            SET [Name] = @Name, [NameEs] = COALESCE(@NameEs, [NameEs]),
                [RgbR] = COALESCE(@RgbR, [RgbR]), [RgbG] = COALESCE(@RgbG, [RgbG]), [RgbB] = COALESCE(@RgbB, [RgbB]),
                [LabL] = COALESCE(@L, [LabL]), [LabA] = COALESCE(@A, [LabA]), [LabB] = COALESCE(@B, [LabB]),
                [HexCode] = COALESCE(@HexCode, [HexCode]),
                [BrandCode] = COALESCE(@BrandCode, [BrandCode]),
                [Category] = COALESCE(@Category, [Category]),
                [Finish] = COALESCE(@Finish, [Finish]),
                [ReleasedYear] = COALESCE(@ReleasedYear, [ReleasedYear]),
                [IsDeleted] = 0, [UpdatedAt] = GETUTCDATE()
            WHERE [Id] = @Id;

        IF @Barcode IS NOT NULL AND @BarcodeDerived = 1
           AND EXISTS (SELECT 1 FROM [dbo].[PaintPackages] WHERE [Barcode] = @Barcode AND [PaintId] <> @Id)
            SET @Barcode = NULL;

        IF @VolumeMl IS NOT NULL OR @PackageCode IS NOT NULL OR @Barcode IS NOT NULL
        BEGIN
            DECLARE @PackageId INT;
            SELECT TOP (1) @PackageId = [Id] FROM [dbo].[PaintPackages] WITH (UPDLOCK, HOLDLOCK)
            WHERE [PaintId] = @Id
              AND ((@Barcode IS NOT NULL AND [Barcode] = @Barcode)
                   OR (@VolumeMl IS NOT NULL AND [VolumeMl] = @VolumeMl)
                   OR (@VolumeMl IS NULL AND [VolumeMl] IS NULL))
            ORDER BY CASE WHEN @Barcode IS NOT NULL AND [Barcode] = @Barcode THEN 0
                          WHEN @VolumeMl IS NOT NULL AND [VolumeMl] = @VolumeMl THEN 1 ELSE 2 END, [Id];

            IF @PackageId IS NULL
                INSERT INTO [dbo].[PaintPackages] ([PaintId], [VolumeMl], [PackageCode], [Barcode], [BarcodeDerived])
                VALUES (@Id, @VolumeMl, @PackageCode, @Barcode, CASE WHEN @Barcode IS NOT NULL THEN @BarcodeDerived ELSE 0 END);
            ELSE
                UPDATE [dbo].[PaintPackages]
                SET [VolumeMl] = COALESCE(@VolumeMl, [VolumeMl]),
                    [PackageCode] = COALESCE(@PackageCode, [PackageCode]),
                    [BarcodeDerived] = CASE WHEN @Barcode IS NULL THEN [BarcodeDerived]
                                            WHEN @BarcodeDerived = 1 THEN CASE WHEN [Barcode] IS NULL THEN 1 ELSE [BarcodeDerived] END
                                            ELSE 0 END,
                    [Barcode] = CASE WHEN @Barcode IS NULL THEN [Barcode]
                                     WHEN @BarcodeDerived = 1 THEN COALESCE([Barcode], @Barcode)
                                     ELSE @Barcode END
                WHERE [Id] = @PackageId;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Id AS [PaintId];
END
