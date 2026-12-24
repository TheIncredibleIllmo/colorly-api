# Database Migration Strategy (Flyway)

Resolves pendings #1 ("Flyway strategy is required") and #15 ("database folder for migrations and repeatable is needed").

## Why Flyway

The original MVP doc proposed DbUp/Fluent Migrator. Flyway replaces that choice because it has first-class, distinct support for the two migration kinds this project actually needs — **versioned** (schema) and **repeatable** (stored procedures/views/functions) — matching the explicit requirement that stored procedures don't need historical versions and can simply be overwritten on each deploy. Flyway runs as a CLI/Docker step (`flyway/flyway` image), not a NuGet package — invoked from the Azure Pipelines release stage and, once the .NET Aspire AppHost exists, from local dev startup too (see [dotnet-aspire.md](../architecture/dotnet-aspire.md)).

## Two kinds of migration

### 1. Versioned migrations — schema changes

Path: `database/migrations/`
Naming: `V{major}.{minor}__{description}.sql` (e.g. `V1__initial_schema.sql`, `V2__add_paint_finish_index.sql`)

Rules:
- **Immutable once merged.** Flyway checksums every versioned file and refuses to run if a previously-applied file changed. Fix a mistake by writing a new forward migration, never by editing an old one.
- One logical change per file (one table, one index, one column) — keeps rollback scope small and `flyway history` readable.
- Every non-additive versioned migration gets a paired rollback script under `database/migrations/rollback/U{version}__{description}.sql`. **`flyway undo` is a paid feature and fails on the open-source edition used here**, so prefer a new forward migration. When a rollback script is needed, run it with `sqlcmd -I -b`, and have the script delete its own version's row from `flyway_schema_history` in the same transaction, otherwise Flyway still counts that version as applied. The open-source edition ignores the `U` files during `validate` and `migrate`. Rehearse rollbacks in `dev` (and, for risky ones, against a restored copy of prod in a scratch database) before every release that includes one.
- Destructive changes (drop column, drop table) go through **expand/contract**: expand (add new nullable column) → backfill → migrate app code → contract (drop old column), each step a separate versioned migration in a separate deploy — never one migration that both adds and removes in the same release.

### 2. Repeatable migrations — stored procedures, views, functions

Path: `database/repeatable/StoredProcedures/`, `database/repeatable/Views/`, `database/repeatable/Functions/`
Naming: `R__{name}.sql` (e.g. `R__sp_FindEquivalentPaints.sql`, `R__vw_ActiveRecipes.sql`)

Rules:
- Written as `CREATE OR ALTER PROCEDURE` / `CREATE OR ALTER VIEW` — **not versioned**. Flyway re-runs a repeatable migration whenever its file checksum changes, in filename order, after all pending versioned migrations on that deploy.
- Safe to overwrite in place — this is the explicit ask in pendings #1: the file *is* the current definition, no history needed inside Flyway.
- Flyway runs repeatable migrations in order of **description** (the file name after `R__`), not by folder. Today's prefixes give functions (`fn_`), then procedures (`sp_`), then views (`vw_`). SQL Server lets a procedure be created before what it reads, but a view can't reference a view that sorts after it.
- A view written as `SELECT *` doesn't pick up a new column until its own file changes. A versioned migration that alters a table must also run `sp_refreshview` on the views over it.
- A successful `migrate` doesn't prove a procedure works: a missing function is only reported when the procedure is called. Integration tests call every procedure.
- Still gets code review and an xUnit/integration test — "not versioned in Flyway" doesn't mean "untested."
- **Deleting a repeatable file that dev has already applied breaks the next deploy.** Flyway then reports the history row as "not resolved locally" and `validate` fails. To remove one: add a versioned `DROP PROCEDURE IF EXISTS` (or `DROP VIEW`) migration in the same change, and mark the file's history row as deleted before the deploy. Flyway's `repair` does that, but it also realigns checksums of outdated repeatables, so it can stop a changed procedure from being re-applied. Prefer the narrow fix: insert one `DELETE` row for that description into `flyway_schema_history`, the way `repair` does. Check with `flyway info` afterwards. Done for `sp_PurgeE2EData` on 2026-12-23.
- Must not assume schema objects that don't exist yet at that point in the versioned chain (e.g. `sp_FindEquivalentPaints` reads `Paints.LabL`, so the versioned migration adding that column must already have run). Flyway's ordering — all pending versioned migrations before any repeatable ones — makes this a non-issue in practice.

## Execution order per deploy

1. `flyway validate -ignoreMigrationPatterns='*:pending'` — fails the build loudly if a checksum mismatch is detected on a versioned file, instead of drifting silently. Without the pattern, `validate` also fails on every migration not yet applied.
2. `flyway migrate` — applies pending versioned migrations in order, then re-runs any changed repeatable migrations.
3. CI (Azure Pipelines) runs this against a disposable test database first as a gate; only a green run promotes the same migration set through `dev`, then (after manual approval) production. There is no `staging`; see [../devops/environments.md](../devops/environments.md) for the mitigations that replace it. See [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md).
4. Locally, the same two steps run automatically once the .NET Aspire AppHost is wired up, against the AppHost's SQL Server container — no manual step for developers.

## Environments & config

- A checked-in `flyway.conf` (no secrets) points `locations` at the versioned and repeatable folders.
- Pin the `flyway/flyway` image to one version everywhere (AppHost, CI, CD). The schema was checked with 13.15.0.
- Per-environment connection strings come from Azure Key Vault references injected as pipeline variables — never committed to the repo.

## Proposed folder layout

On disk in `database/`, except the `rollback/` script, which is not written yet. The SQL files are the source of truth from here on; [schema.md](schema.md) explains them.

```
database/
  README.md
  migrations/
    V1__initial_schema.sql
    V2__add_code_list_type.sql
    V3__add_recipe_ingredient_type.sql
    V4__seed_brands.sql
    V5__catalog_import.sql
    V6__recipe_lengths.sql
    V7__add_paint_category.sql
    rollback/
      U1__initial_schema.sql
  repeatable/
    StoredProcedures/
      R__sp_AddFavoritePaint.sql
      R__sp_AddToInventory.sql
      R__sp_CreateCatalogImport.sql
      R__sp_CreatePaintRecipe.sql
      R__sp_DeleteRecipe.sql
      R__sp_EraseUser.sql
      R__sp_FindEquivalentPaints.sql
      R__sp_FindPaintByBarcode.sql
      R__sp_FindPaintsByBrandCode.sql
      R__sp_GetCatalogImport.sql
      R__sp_GetPaintById.sql
      R__sp_GetRecipeById.sql
      R__sp_GetTopEquivalencies.sql
      R__sp_ListBrands.sql
      R__sp_ListFavoritePaints.sql
      R__sp_ListInventory.sql
      R__sp_ListPaints.sql
      R__sp_ListUserRecipes.sql
      R__sp_RemoveFavoritePaint.sql
      R__sp_RemoveFromInventory.sql
      R__sp_SaveCatalogImportRow.sql
      R__sp_SuspendUser.sql
      R__sp_UpdateRecipe.sql
      R__sp_UpdateUserAvatar.sql
      R__sp_UpsertPaint.sql
      R__sp_UpsertUser.sql
    Views/
      R__vw_ActivePaints.sql
      R__vw_ActiveUsers.sql
      R__vw_ActiveRecipes.sql
      R__vw_ActiveBrands.sql
      R__vw_TopPaintEquivalencies.sql
    Functions/
      R__fn_RGBtoLAB.sql
      R__fn_DeltaE2000.sql
```

Note: text search is Meilisearch's job ([../architecture/search-strategy.md](../architecture/search-strategy.md)). The database's part is small: `sp_ListPaintSearchDocuments` (what to index), the `dbo.PaintMatchTableType` type (`V11`) and the `@UseMatches` / `@Matches` parameters of the three list procedures.

Full schema (tables, ERD, DDL) lives in [schema.md](schema.md).

Locally, `scripts/migrate.sh` at the repo root runs `flyway validate` + `flyway migrate` against the Aspire AppHost's SQL container with one command — the same two steps CI runs in [ci-cd-strategy.md](../devops/ci-cd-strategy.md), so a migration is verified before it's ever pushed. See [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-layout) for the rest of the root-level script layout.
