using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;

namespace Colorly.Api.IntegrationTests.Database;

public class SchemaTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;

    private static string[] ScriptNames(string folder) =>
        Directory.GetFiles(Path.Combine(DatabaseFixture.DatabaseFolder, "repeatable", folder), "R__*.sql")
            .Select(f => Path.GetFileNameWithoutExtension(f)[3..])
            .Order(StringComparer.Ordinal)
            .ToArray();

    private string[] Names(string sql) => Admin.Query<string>(sql).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void All_tables_are_created() => Assert.Equal(
        ["AdminAuditLog", "Brands", "CatalogImportChanges", "CatalogImportRows", "CatalogImports", "PaintEquivalencies", "PaintOtherBarcodes", "PaintPackages", "PaintRecipes", "Paints",
         "ProjectPhotoColors", "ProjectPhotos", "ProjectStepPaints", "ProjectSteps", "Projects", "RecipeIngredients", "ShoppingListItems", "UserFavorites", "UserPaintInventory", "Users"],
        Names("SELECT name FROM sys.tables WHERE name <> 'flyway_schema_history'"));

    [Theory]
    [InlineData("StoredProcedures", "SELECT name FROM sys.procedures")]
    [InlineData("Views", "SELECT name FROM sys.views")]
    [InlineData("Functions", "SELECT name FROM sys.objects WHERE type IN ('FN','IF','TF')")]
    public void Every_repeatable_script_creates_its_object(string folder, string sql) =>
        Assert.Equal(ScriptNames(folder), Names(sql));

    [Fact]
    public void Every_migration_script_is_recorded_as_successful()
    {
        var scripts = Directory.GetFiles(DatabaseFixture.DatabaseFolder, "*__*.sql", SearchOption.AllDirectories)
            .Count(f => Path.GetFileName(f)[0] is 'V' or 'R');
        Assert.Equal(scripts, Count("flyway_schema_history WHERE success = 1"));
    }

    [Fact]
    public void App_login_cannot_read_tables() =>
        Assert.Equal(229, SqlError(() => App.Query("SELECT * FROM Paints").ToList()));

    [Fact]
    public void Every_procedure_that_opens_a_transaction_sets_XACT_ABORT_ON() =>
        Assert.Empty(Names("""
            SELECT OBJECT_NAME(object_id) FROM sys.sql_modules
            WHERE OBJECTPROPERTY(object_id, 'IsProcedure') = 1
              AND definition LIKE '%BEGIN TRAN%' AND definition NOT LIKE '%SET XACT_ABORT ON%'
            """));

    [Fact]
    public async Task A_timeout_inside_a_procedure_leaves_no_transaction_open()
    {
        var ct = TestContext.Current.CancellationToken;
        AddUser("user-1");

        // Another session holds Users, so sp_EraseUser waits inside its transaction until the 1-second timeout.
        await using var holder = new SqlConnection(_database.AdminConnectionString);
        await holder.OpenAsync(ct);
        await using var hold = holder.BeginTransaction();
        await holder.ExecuteAsync("SELECT TOP 0 * FROM Users WITH (TABLOCKX, HOLDLOCK)", transaction: hold);

        var settings = new SqlConnectionStringBuilder(_database.AppConnectionString) { CommandTimeout = 1, Pooling = false };
        await using var app = new SqlConnection(settings.ConnectionString);
        await app.OpenAsync(ct);
        var timeout = await Assert.ThrowsAsync<SqlException>(() =>
            app.ExecuteAsync("sp_EraseUser", new { UserId = "user-1" }, commandType: CommandType.StoredProcedure));

        Assert.Equal(-2, timeout.Number);
        Assert.Equal(0, await app.ExecuteScalarAsync<int>("SELECT @@TRANCOUNT")); // rolled back, so its locks are gone
    }

    // Checks that each procedure's name appears in a test file, so a new one cannot be added untested.
    [Fact]
    public void Every_stored_procedure_is_named_in_a_test()
    {
        var tests = string.Concat(Directory.GetFiles(SourceFolder(), "*Test*.cs").Select(File.ReadAllText));
        Assert.All(ScriptNames("StoredProcedures"), p => Assert.Contains($"\"{p}\"", tests));
    }

    private static string SourceFolder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
