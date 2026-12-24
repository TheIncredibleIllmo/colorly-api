#!/usr/bin/env bash
# Removes what the browser tests (colorly-e2e) leave in the LOCAL database: their users, paints, categories, brands,
# imports and recipes, with everything that points at them. Real data is never touched.
#
#   ./scripts/purge-e2e-data.sh            dry run: counts what would go
#   ./scripts/purge-e2e-data.sh --apply    deletes it, in one transaction (all or nothing)
#
# The AppHost must be running. Afterwards run Admin > Import > Rebuild search index so the search drops the purged paints.
# What counts as test data (the names the tests use, see colorly-e2e tests/support/api.ts and tests/admin.spec.ts):
#   users    whose id starts with e2e-, painter- or other-
#   brands   named "E2E Brand ..."
#   paints   with a brand code starting E2E, a category starting "E2E ", named "Bottles Paint ...",
#            created by a test user, or belonging to a test brand
#   imports  uploaded as paints-E2EI-*.csv or by a test user
set -euo pipefail

apply=0
case "${1:-}" in
  "") ;;
  --apply) apply=1 ;;
  *) echo "usage: ./scripts/purge-e2e-data.sh [--apply]" >&2; exit 1 ;;
esac

container="$(docker ps --format '{{.Names}}' | grep -E '^sql-' | head -1 || true)"
if [ -z "$container" ]; then
  echo "No SQL Server container is running. Start the AppHost: dotnet run --project Colorly.AppHost" >&2
  exit 1
fi
password="$(docker inspect "$container" --format '{{range .Config.Env}}{{println .}}{{end}}' | sed -n 's/^MSSQL_SA_PASSWORD=//p')"

read -r -d '' sql <<SQL || true
SET NOCOUNT ON;
SET XACT_ABORT ON;

CREATE TABLE #Users (Id NVARCHAR(450) PRIMARY KEY);
INSERT #Users SELECT Id FROM dbo.Users WHERE Id LIKE N'e2e-%' OR Id LIKE N'painter-%' OR Id LIKE N'other-%';

CREATE TABLE #Brands (Id INT PRIMARY KEY);
INSERT #Brands SELECT Id FROM dbo.Brands WHERE Name LIKE N'E2E Brand %';

CREATE TABLE #Paints (Id INT PRIMARY KEY);
INSERT #Paints SELECT Id FROM dbo.Paints
 WHERE BrandCode LIKE N'E2E%-%' OR Category LIKE N'E2E %' OR Name LIKE N'Bottles Paint %'
    OR CreatedBy IN (SELECT Id FROM #Users) OR BrandId IN (SELECT Id FROM #Brands);

CREATE TABLE #Imports (Id INT PRIMARY KEY);
INSERT #Imports SELECT Id FROM dbo.CatalogImports WHERE FileName LIKE N'paints-E2EI-%' OR CreatedBy IN (SELECT Id FROM #Users);

CREATE TABLE #Recipes (Id INT PRIMARY KEY);
INSERT #Recipes SELECT Id FROM dbo.PaintRecipes WHERE UserId IN (SELECT Id FROM #Users);

SELECT N'users' AS [what], COUNT(*) AS [rows] FROM #Users
UNION ALL SELECT N'brands', COUNT(*) FROM #Brands
UNION ALL SELECT N'paints', COUNT(*) FROM #Paints
UNION ALL SELECT N'imports', COUNT(*) FROM #Imports
UNION ALL SELECT N'recipes', COUNT(*) FROM #Recipes
UNION ALL SELECT N'paints left (real)', COUNT(*) FROM dbo.Paints WHERE Id NOT IN (SELECT Id FROM #Paints)
UNION ALL SELECT N'users left (real)', COUNT(*) FROM dbo.Users WHERE Id NOT IN (SELECT Id FROM #Users)
UNION ALL SELECT N'favorites/pots/recipe lines of real users on test paints',
  (SELECT COUNT(*) FROM dbo.UserFavorites WHERE PaintId IN (SELECT Id FROM #Paints) AND UserId NOT IN (SELECT Id FROM #Users))
+ (SELECT COUNT(*) FROM dbo.UserPaintInventory WHERE PaintId IN (SELECT Id FROM #Paints) AND UserId NOT IN (SELECT Id FROM #Users))
+ (SELECT COUNT(*) FROM dbo.RecipeIngredients WHERE PaintId IN (SELECT Id FROM #Paints) AND RecipeId NOT IN (SELECT Id FROM #Recipes));

IF ${apply} = 1
BEGIN
  BEGIN TRANSACTION;
  DELETE FROM dbo.ProjectStepPaints WHERE PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.ProjectPhotoColors WHERE PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.ProjectSteps -- its paints go with it
   WHERE ProjectId IN (SELECT Id FROM dbo.Projects WHERE UserId IN (SELECT Id FROM #Users))
      OR RecipeId IN (SELECT Id FROM #Recipes);
  DELETE FROM dbo.Projects WHERE UserId IN (SELECT Id FROM #Users);
  DELETE FROM dbo.ShoppingListItems WHERE UserId IN (SELECT Id FROM #Users) OR PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.RecipeIngredients WHERE RecipeId IN (SELECT Id FROM #Recipes) OR PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.PaintRecipes WHERE Id IN (SELECT Id FROM #Recipes);
  DELETE FROM dbo.UserFavorites WHERE UserId IN (SELECT Id FROM #Users) OR PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.UserPaintInventory WHERE UserId IN (SELECT Id FROM #Users) OR PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.PaintEquivalencies WHERE SourcePaintId IN (SELECT Id FROM #Paints) OR EquivalentPaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.PaintOtherBarcodes WHERE PaintId IN (SELECT Id FROM #Paints) OR ImportId IN (SELECT Id FROM #Imports);
  DELETE FROM dbo.CatalogImportChanges WHERE ImportId IN (SELECT Id FROM #Imports) OR PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.CatalogImportRows WHERE ImportId IN (SELECT Id FROM #Imports);
  DELETE FROM dbo.CatalogImports WHERE Id IN (SELECT Id FROM #Imports);
  DELETE FROM dbo.PaintPackages WHERE PaintId IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.Paints WHERE Id IN (SELECT Id FROM #Paints);
  DELETE FROM dbo.Brands WHERE Id IN (SELECT Id FROM #Brands);
  DELETE FROM dbo.AdminAuditLog WHERE UserId IN (SELECT Id FROM #Users);
  DELETE FROM dbo.Users WHERE Id IN (SELECT Id FROM #Users);
  COMMIT TRANSACTION;
  SELECT N'deleted' AS [result];
END
SQL

# -I: the tables have indexed views and computed columns, which need QUOTED_IDENTIFIER ON (sqlcmd's default is off).
docker exec "$container" /opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$password" -d ColorlyDb -b -W -s ' | ' -Q "$sql"

if [ "$apply" = 0 ]; then
  echo
  echo "Dry run: nothing was deleted. Run with --apply to delete."
else
  echo
  echo "Done. Now rebuild the search index: Admin > Import > Rebuild search index."
fi
