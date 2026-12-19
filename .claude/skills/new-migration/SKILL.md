---
name: new-migration
description: Scaffold a versioned Flyway migration for a schema change (table, column, index, type) with the next free V number, plus a rollback script when the change is not purely additive. Use when the database schema must change.
---

# New versioned migration

1. List `database/migrations/V*.sql` and take the highest number; the new file is the next one: `database/migrations/V{n}__{snake_case_description}.sql`. Never edit a merged `V` file.
2. One logical change per file (one table, one index, one column). Write it so it can be applied once to a database that already holds data: add a column as nullable or with a default, backfill in the same file.
3. Stored procedures, views and functions are **not** migrations: they go in `database/repeatable/` (use the `new-repeatable-sproc` skill). If the change alters a table that a repeatable object reads, update that object in the same change.
4. If the change is not purely additive (drops, renames, type changes, constraints on existing data), add `database/migrations/rollback/U{n}__{same_description}.sql`. It must reverse the change and delete its own version row from `flyway_schema_history` in the same transaction. Flyway Community does not run `U` files; they are run by hand with `sqlcmd -I -b` (see `docs/database/migration-strategy.md`).
5. Update `docs/database/schema.md` if the schema it describes changed.
6. Check it: `./scripts/test.sh` migrates a fresh SQL Server with Flyway (needs Docker). Add or extend a test in `tests/Colorlyb.Api.IntegrationTests/Database/`, for example in `SchemaTests.cs`.
7. Use the `sql-migration-reviewer` agent on the result.
