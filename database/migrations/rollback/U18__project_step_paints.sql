-- Undoes V18: a step has one paint again. A step with several keeps the first; the others are lost.
-- Run by hand with `sqlcmd -I -b`, then deploy the API and the R__sp_*Project*.sql files from before V18.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

ALTER TABLE [dbo].[ProjectSteps] ADD [PaintId] INT NULL;
EXEC (N'UPDATE s SET [PaintId] = p.[PaintId] FROM [dbo].[ProjectSteps] s
        JOIN [dbo].[ProjectStepPaints] p ON p.[StepId] = s.[Id] AND p.[Order] = 1;
        ALTER TABLE [dbo].[ProjectSteps] ADD
            CONSTRAINT [FK_StepPaint] FOREIGN KEY ([PaintId]) REFERENCES [dbo].[Paints]([Id]),
            CONSTRAINT [CK_Step_OneSource] CHECK ([PaintId] IS NULL OR [RecipeId] IS NULL);');

DROP TABLE [dbo].[ProjectStepPaints];
DROP PROCEDURE IF EXISTS [dbo].[sp_SaveProject];
DROP TYPE [dbo].[ProjectStepPaintTableType];
DROP TYPE [dbo].[ProjectStepTableType];
CREATE TYPE [dbo].[ProjectStepTableType] AS TABLE (
    [Order] SMALLINT NOT NULL, [Stage] NVARCHAR(16) NOT NULL, [PaintId] INT NULL, [RecipeId] INT NULL,
    [Note] NVARCHAR(512) NULL, [IsDone] BIT NOT NULL);

DELETE FROM [dbo].[flyway_schema_history] WHERE [version] = N'18';
COMMIT TRANSACTION;
