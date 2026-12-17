CREATE TABLE [dbo].[CatalogImports] (
    [Id] INT IDENTITY(1,1) PRIMARY KEY,
    [FileName] NVARCHAR(260) NOT NULL,
    [TotalRows] INT NOT NULL,
    [CreatedBy] NVARCHAR(450) NOT NULL,
    [CreatedAt] DATETIME DEFAULT GETUTCDATE(),
    CONSTRAINT [FK_ImportUser] FOREIGN KEY ([CreatedBy]) REFERENCES [Users]([Id])
);

CREATE TABLE [dbo].[CatalogImportRows] (
    [ImportId] INT NOT NULL,
    [RowNumber] INT NOT NULL,               -- line number in the CSV file; the header is line 1
    [BrandName] NVARCHAR(200) NULL,         -- as written in the file
    [PaintName] NVARCHAR(200) NULL,
    [Error] NVARCHAR(500) NULL,             -- NULL = imported
    PRIMARY KEY ([ImportId], [RowNumber]),
    CONSTRAINT [FK_ImportRow] FOREIGN KEY ([ImportId]) REFERENCES [CatalogImports]([Id])
);
