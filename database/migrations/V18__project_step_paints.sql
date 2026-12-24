-- A project step can use up to six paints (it had one). The paints move to their own table, in the order they are used.
-- Not additive: rollback/U18__project_step_paints.sql puts the single paint back.
CREATE TABLE [dbo].[ProjectStepPaints] (
    [StepId] INT NOT NULL,
    [Order] TINYINT NOT NULL,
    [PaintId] INT NOT NULL,
    CONSTRAINT [PK_ProjectStepPaints] PRIMARY KEY ([StepId], [Order]),
    CONSTRAINT [UQ_StepPaint_Once] UNIQUE ([StepId], [PaintId]),
    CONSTRAINT [FK_StepPaintStep] FOREIGN KEY ([StepId]) REFERENCES [dbo].[ProjectSteps]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_StepPaintPaint] FOREIGN KEY ([PaintId]) REFERENCES [dbo].[Paints]([Id]),
    CONSTRAINT [CK_StepPaint_Order] CHECK ([Order] BETWEEN 1 AND 6)
);
GO

INSERT INTO [dbo].[ProjectStepPaints] ([StepId], [Order], [PaintId])
SELECT [Id], 1, [PaintId] FROM [dbo].[ProjectSteps] WHERE [PaintId] IS NOT NULL;
GO

ALTER TABLE [dbo].[ProjectSteps] DROP CONSTRAINT [CK_Step_OneSource], CONSTRAINT [FK_StepPaint];
ALTER TABLE [dbo].[ProjectSteps] DROP COLUMN [PaintId];
GO

-- A type cannot change while a procedure uses it; sp_SaveProject is created again right after (it is a repeatable migration).
DROP PROCEDURE IF EXISTS [dbo].[sp_SaveProject];
DROP TYPE [dbo].[ProjectStepTableType];
GO

CREATE TYPE [dbo].[ProjectStepTableType] AS TABLE (
    [Order] SMALLINT NOT NULL,
    [Stage] NVARCHAR(16) NOT NULL,
    [RecipeId] INT NULL,
    [Note] NVARCHAR(512) NULL,
    [IsDone] BIT NOT NULL
);
GO

CREATE TYPE [dbo].[ProjectStepPaintTableType] AS TABLE (
    [StepOrder] SMALLINT NOT NULL,
    [Order] TINYINT NOT NULL,
    [PaintId] INT NOT NULL
);
