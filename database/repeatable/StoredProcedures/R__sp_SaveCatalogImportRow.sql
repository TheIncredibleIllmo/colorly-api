CREATE OR ALTER PROCEDURE [dbo].[sp_SaveCatalogImportRow]
    @ImportId INT, @RowNumber INT,
    @BrandName NVARCHAR(200) = NULL, @PaintName NVARCHAR(200) = NULL,
    @Error NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[CatalogImportRows]
    SET [BrandName] = @BrandName, [PaintName] = @PaintName, [Error] = @Error
    WHERE [ImportId] = @ImportId AND [RowNumber] = @RowNumber;

    IF @@ROWCOUNT = 0
        INSERT INTO [dbo].[CatalogImportRows] ([ImportId], [RowNumber], [BrandName], [PaintName], [Error])
        VALUES (@ImportId, @RowNumber, @BrandName, @PaintName, @Error);
END
