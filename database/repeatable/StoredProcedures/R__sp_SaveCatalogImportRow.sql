-- @Cancelled marks a row the cancel skipped. A row saved without an error after the import was cancelled was undone
-- by the cancel (its change was recorded before it), so it is saved as cancelled too, never as a success.
CREATE OR ALTER PROCEDURE [dbo].[sp_SaveCatalogImportRow]
    @ImportId INT, @RowNumber INT,
    @BrandName NVARCHAR(200) = NULL, @PaintName NVARCHAR(200) = NULL,
    @Error NVARCHAR(500) = NULL, @Cancelled BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    IF @Error IS NULL AND EXISTS (SELECT 1 FROM [dbo].[CatalogImports] WHERE [Id] = @ImportId AND [CancelledAt] IS NOT NULL)
        SET @Cancelled = 1;

    UPDATE [dbo].[CatalogImportRows]
    SET [BrandName] = @BrandName, [PaintName] = @PaintName, [Error] = @Error, [Cancelled] = @Cancelled
    WHERE [ImportId] = @ImportId AND [RowNumber] = @RowNumber;

    IF @@ROWCOUNT = 0
        INSERT INTO [dbo].[CatalogImportRows] ([ImportId], [RowNumber], [BrandName], [PaintName], [Error], [Cancelled])
        VALUES (@ImportId, @RowNumber, @BrandName, @PaintName, @Error, @Cancelled);
END
