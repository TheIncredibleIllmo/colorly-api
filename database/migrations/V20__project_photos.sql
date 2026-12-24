-- Photos of a painting project, and the colors picked on each. The pictures are in private Blob Storage; the rows hold their names.
-- rollback/U20__project_photos.sql undoes it.
CREATE TABLE [dbo].[ProjectPhotos] (
    [Id] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_ProjectPhotos] PRIMARY KEY,
    [ProjectId] INT NOT NULL,
    [BlobName] CHAR(32) NOT NULL,     -- project-photos/{userId}/{projectId}/{BlobName}-{size}.webp
    [Width] SMALLINT NOT NULL,        -- of the large size, so a screen can keep its place while it loads
    [Height] SMALLINT NOT NULL,
    [CreatedAt] DATETIME2 NOT NULL CONSTRAINT [DF_ProjectPhotos_CreatedAt] DEFAULT GETUTCDATE(),
    CONSTRAINT [FK_PhotoProject] FOREIGN KEY ([ProjectId]) REFERENCES [dbo].[Projects]([Id]) ON DELETE CASCADE,
    INDEX [IX_ProjectPhotos_Project] ([ProjectId], [Id])
);
GO

-- A point on a photo, its color, and the paint chosen for it. X and Y are parts of the width and the height, 0 to 1.
CREATE TABLE [dbo].[ProjectPhotoColors] (
    [PhotoId] INT NOT NULL,
    [Order] TINYINT NOT NULL,
    [X] DECIMAL(5,4) NOT NULL,
    [Y] DECIMAL(5,4) NOT NULL,
    [HexCode] CHAR(7) NOT NULL,
    [PaintId] INT NULL,
    CONSTRAINT [PK_ProjectPhotoColors] PRIMARY KEY ([PhotoId], [Order]),
    CONSTRAINT [FK_PhotoColorPhoto] FOREIGN KEY ([PhotoId]) REFERENCES [dbo].[ProjectPhotos]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_PhotoColorPaint] FOREIGN KEY ([PaintId]) REFERENCES [dbo].[Paints]([Id]),
    CONSTRAINT [CK_PhotoColor_Order] CHECK ([Order] BETWEEN 1 AND 12),
    CONSTRAINT [CK_PhotoColor_Point] CHECK ([X] BETWEEN 0 AND 1 AND [Y] BETWEEN 0 AND 1)
);
GO

CREATE TYPE [dbo].[ProjectPhotoColorTableType] AS TABLE (
    [Order] TINYINT NOT NULL,
    [X] DECIMAL(5,4) NOT NULL,
    [Y] DECIMAL(5,4) NOT NULL,
    [HexCode] CHAR(7) NOT NULL,
    [PaintId] INT NULL
);
