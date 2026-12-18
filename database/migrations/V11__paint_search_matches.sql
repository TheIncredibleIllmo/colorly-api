-- The paints a text search found, best match first: Meilisearch (see docs/architecture/search-strategy.md) answers
-- "which paints match the words typed" and the list procedures apply every other filter and the paging to them.
CREATE TYPE [dbo].[PaintMatchTableType] AS TABLE
(
    [PaintId] INT NOT NULL PRIMARY KEY,
    [Rank]    INT NOT NULL
);
