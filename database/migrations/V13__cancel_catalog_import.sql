-- Cancelling a catalog import: an Admin can stop one and undo what it already did.
-- Purely additive (new columns with defaults, one new table): no rollback script. See docs/workflows/database-seeding.md.

ALTER TABLE [dbo].[CatalogImports] ADD
    [CancelledAt] DATETIME NULL,              -- NULL until an Admin cancels; rows that arrive afterwards are skipped
    [CancelledBy] NVARCHAR(450) NULL,
    CONSTRAINT [FK_ImportCancelledBy] FOREIGN KEY ([CancelledBy]) REFERENCES [Users]([Id]);
GO

-- A row the cancel skipped or undid. Such a row is neither a success nor a failure.
ALTER TABLE [dbo].[CatalogImportRows] ADD [Cancelled] BIT NOT NULL CONSTRAINT [DF_ImportRowCancelled] DEFAULT 0;
GO

-- What each imported row changed, written in the same transaction as the change, so a cancel can undo it.
-- PaintBefore / PackageBefore hold the stored values before an update, as JSON; they are NULL for a row the import created.
-- The first row to touch a paint keeps the original: a later row (or a redelivered message) never overwrites it.
CREATE TABLE [dbo].[CatalogImportChanges] (
    [ImportId] INT NOT NULL,
    [RowNumber] INT NOT NULL,
    [PaintId] INT NOT NULL,
    [PaintCreated] BIT NOT NULL,
    [PaintBefore] NVARCHAR(MAX) NULL,
    [PackageId] INT NULL,
    [PackageCreated] BIT NOT NULL DEFAULT 0,
    [PackageBefore] NVARCHAR(MAX) NULL,
    PRIMARY KEY ([ImportId], [RowNumber]),
    CONSTRAINT [FK_ImportChangeImport] FOREIGN KEY ([ImportId]) REFERENCES [CatalogImports]([Id]),
    INDEX [idx_import_change_paint] ([ImportId], [PaintId])
);
GO
