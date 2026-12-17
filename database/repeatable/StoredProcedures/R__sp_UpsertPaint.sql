-- Matches on brand + normalized brand code when there is a code, else brand + category + name.
-- A line without a category only matches paints without one.
CREATE OR ALTER PROCEDURE [dbo].[sp_UpsertPaint]
    @BrandId INT,
    @Name NVARCHAR(64),
    @RgbR SMALLINT, @RgbG SMALLINT, @RgbB SMALLINT,
    @HexCode NVARCHAR(8),
    @L DECIMAL(5,2) = NULL, @A DECIMAL(5,2) = NULL, @B DECIMAL(5,2) = NULL,  -- computed from RGB when left out
    @BrandCode NVARCHAR(32) = NULL,
    @Barcode NVARCHAR(14) = NULL,
    @Category NVARCHAR(64) = NULL,
    @Finish NVARCHAR(64) = NULL,
    @ReleasedYear SMALLINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Id INT;
    DECLARE @Code NVARCHAR(32) = UPPER(REPLACE(REPLACE(REPLACE(@BrandCode, ' ', ''), '.', ''), '-', ''));
    IF @L IS NULL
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
            INSERT INTO [dbo].[Paints] ([BrandId], [Name], [RgbR], [RgbG], [RgbB], [LabL], [LabA], [LabB],
                                        [HexCode], [BrandCode], [Barcode], [Category], [Finish], [ReleasedYear])
            VALUES (@BrandId, @Name, @RgbR, @RgbG, @RgbB, @L, @A, @B,
                    @HexCode, @BrandCode, @Barcode, @Category, @Finish, @ReleasedYear);
            SET @Id = SCOPE_IDENTITY();
        END
        ELSE
            -- IsDeleted = 0 restores a removed paint. A blank CSV cell never erases a stored value.
            UPDATE [dbo].[Paints]
            SET [Name] = @Name, [RgbR] = @RgbR, [RgbG] = @RgbG, [RgbB] = @RgbB,
                [LabL] = @L, [LabA] = @A, [LabB] = @B, [HexCode] = @HexCode,
                [BrandCode] = COALESCE(@BrandCode, [BrandCode]),
                [Barcode] = COALESCE(@Barcode, [Barcode]),
                [Category] = COALESCE(@Category, [Category]),
                [Finish] = COALESCE(@Finish, [Finish]),
                [ReleasedYear] = COALESCE(@ReleasedYear, [ReleasedYear]),
                [IsDeleted] = 0, [UpdatedAt] = GETUTCDATE()
            WHERE [Id] = @Id;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    SELECT @Id AS [PaintId];
END
