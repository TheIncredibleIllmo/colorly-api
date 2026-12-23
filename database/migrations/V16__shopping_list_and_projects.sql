-- Shopping list, "running low" and painting projects. All private to one person.

-- "Running low" on a paint in Existences; turning it on also puts the paint on the shopping list.
ALTER TABLE [dbo].[UserPaintInventory] ADD [IsLow] BIT NOT NULL CONSTRAINT [DF_Inventory_IsLow] DEFAULT 0;
GO

CREATE TABLE [dbo].[ShoppingListItems] (
    [UserId] NVARCHAR(450) NOT NULL,
    [PaintId] INT NOT NULL,
    [Quantity] INT NOT NULL CONSTRAINT [DF_Shopping_Quantity] DEFAULT 1,
    [AddedAt] DATETIME2 NOT NULL CONSTRAINT [DF_Shopping_AddedAt] DEFAULT GETUTCDATE(),
    CONSTRAINT [PK_ShoppingListItems] PRIMARY KEY ([UserId], [PaintId]),
    CONSTRAINT [FK_ShoppingUser] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_ShoppingPaint] FOREIGN KEY ([PaintId]) REFERENCES [dbo].[Paints]([Id]),
    CONSTRAINT [CK_Shopping_Quantity] CHECK ([Quantity] BETWEEN 1 AND 999)
);
GO

-- A project is a miniature or an army: its steps in order, each with an optional paint or recipe.
CREATE TABLE [dbo].[Projects] (
    [Id] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_Projects] PRIMARY KEY,
    [UserId] NVARCHAR(450) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [Notes] NVARCHAR(1024) NULL,
    [CreatedAt] DATETIME2 NOT NULL CONSTRAINT [DF_Projects_CreatedAt] DEFAULT GETUTCDATE(),
    [UpdatedAt] DATETIME2 NULL,
    [IsDeleted] BIT NOT NULL CONSTRAINT [DF_Projects_IsDeleted] DEFAULT 0,
    CONSTRAINT [FK_ProjectUser] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users]([Id]) ON DELETE CASCADE,
    INDEX [IX_Projects_User] ([UserId], [CreatedAt] DESC)
);
GO

CREATE TABLE [dbo].[ProjectSteps] (
    [Id] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_ProjectSteps] PRIMARY KEY,
    [ProjectId] INT NOT NULL,
    [Order] SMALLINT NOT NULL,
    [Stage] NVARCHAR(16) NOT NULL,       -- Primer, Basecoat, Shade, Layer, Highlight, Detail, Varnish or Other (checked by the API)
    [PaintId] INT NULL,
    [RecipeId] INT NULL,
    [Note] NVARCHAR(512) NULL,
    [IsDone] BIT NOT NULL CONSTRAINT [DF_ProjectSteps_IsDone] DEFAULT 0,
    CONSTRAINT [FK_StepProject] FOREIGN KEY ([ProjectId]) REFERENCES [dbo].[Projects]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_StepPaint] FOREIGN KEY ([PaintId]) REFERENCES [dbo].[Paints]([Id]),
    CONSTRAINT [FK_StepRecipe] FOREIGN KEY ([RecipeId]) REFERENCES [dbo].[PaintRecipes]([Id]), -- no cascade: SQL Server allows one path from Users
    CONSTRAINT [CK_Step_OneSource] CHECK ([PaintId] IS NULL OR [RecipeId] IS NULL),
    INDEX [IX_ProjectSteps_Project] ([ProjectId], [Order])
);
GO

CREATE TYPE [dbo].[ProjectStepTableType] AS TABLE (
    [Order] SMALLINT NOT NULL,
    [Stage] NVARCHAR(16) NOT NULL,
    [PaintId] INT NULL,
    [RecipeId] INT NULL,
    [Note] NVARCHAR(512) NULL,
    [IsDone] BIT NOT NULL
);
GO

-- The deployed test web app is gone, so no test data reaches Azure; a laptop uses scripts/purge-e2e-data.sh.
DROP PROCEDURE IF EXISTS [dbo].[sp_PurgeE2EData];
