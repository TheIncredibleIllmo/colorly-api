---
trigger: glob
globs: **/Colorly.Api/**/*.cs, **/Colorly.Core/**/*.cs, **/database/**/*.sql
---

# Data access and SQL

Design: `docs/database/schema.md`, `docs/database/migration-strategy.md`.

- **Dapper and stored procedures**, no EF Core. A handler calls its procedure directly through `IDbConnection` with `CommandType.StoredProcedure`. There is no repository layer: add a shared one only when two slices need the identical query (`docs/architecture/backend-architecture.md`, "When a repository is still justified").
- Always pass parameters; never build SQL from strings.
- **Reads select from the `vw_Active*` views** (`vw_ActivePaints`, `vw_ActiveBrands`, `vw_ActiveUsers`, `vw_ActiveRecipes`), never the base tables, so soft-deleted rows stay out. Writes target the base table.
- **Several tables in one write:** one stored procedure with a table-valued parameter and its own `TRY` / `ROLLBACK`; do not open an `IDbTransaction` in C#. A procedure that opens a transaction starts with `SET XACT_ABORT ON`, so a client timeout rolls it back instead of leaving it, and its locks, open on the connection (`SchemaTests` checks this).
- **Paging** is `OFFSET` / `FETCH` inside the procedure, never `Skip/Take` in C#.
- **Timestamps** are `GETUTCDATE()` inside the procedure.
- **Flyway:** `database/migrations/V{n}__{description}.sql` are versioned and never edited once merged; the next free number is one above the highest `V` file. Functions, views and procedures are repeatable (`database/repeatable/**/R__{name}.sql`, `CREATE OR ALTER`) and may be edited. A migration that is not purely additive needs a script in `database/migrations/rollback/` (see `docs/database/migration-strategy.md`).
- `scripts/migrate.sh` applies the migrations to the SQL Server the AppHost started.
