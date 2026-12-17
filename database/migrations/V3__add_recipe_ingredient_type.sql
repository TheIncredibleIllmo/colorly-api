CREATE TYPE [dbo].[RecipeIngredientTableType] AS TABLE (
    [PaintId] INT NOT NULL,
    [Ratio] DECIMAL(3,2) NOT NULL,
    [Order] SMALLINT NOT NULL
);
