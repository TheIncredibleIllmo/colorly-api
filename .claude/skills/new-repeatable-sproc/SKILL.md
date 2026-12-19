---
name: new-repeatable-sproc
description: Scaffold a repeatable stored procedure, view or function under database/repeatable, following the project's conventions (CREATE OR ALTER, vw_Active views, OFFSET/FETCH paging). Use when a slice needs a new or changed stored procedure.
---

# New repeatable stored procedure

1. File: `database/repeatable/StoredProcedures/R__sp_{Name}.sql` (views in `Views/R__vw_{Name}.sql`, functions in `Functions/R__fn_{Name}.sql`). Flyway re-applies a repeatable file whenever it changes, so edit it in place.
2. Start from this shape (compare `R__sp_GetPaintById.sql` and `R__sp_ListBrands.sql`):

   ```sql
   CREATE OR ALTER PROCEDURE [dbo].[sp_{Name}] @Param INT
   AS
   BEGIN
       SET NOCOUNT ON;
       SELECT p.*, b.[Name] AS [Brand]
       FROM [dbo].[vw_ActivePaints] p
       JOIN [dbo].[vw_ActiveBrands] b ON b.[Id] = p.[BrandId]
       WHERE p.[Id] = @Param;
   END
   ```

3. Rules:
   - Reads select from the `vw_Active*` views, never `Paints`, `Users`, `PaintRecipes` or `Brands` directly. Writes target the base table.
   - Bracket every identifier and schema-qualify with `[dbo]`.
   - Several tables in one write: one procedure, a table-valued parameter, `SET XACT_ABORT ON`, then `BEGIN TRY` / `BEGIN TRAN` / `ROLLBACK` and `THROW`.
   - Paging is `ORDER BY ... OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY`, backed by an index that matches the sort.
   - Timestamps are `GETUTCDATE()` inside the procedure.
   - A user's own data is filtered by `@UserId` inside the procedure.
4. A new table-valued parameter type or a new column needs a versioned migration first (`new-migration` skill).
5. Cover it with a test in `tests/Colorlyb.Api.IntegrationTests/Database/` (real SQL Server, no mocks).
6. Use the `sql-migration-reviewer` agent on the result.
