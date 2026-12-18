using System.Runtime.CompilerServices;

namespace Colorly.Api.IntegrationTests.Database;

public class SchemaTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static string[] ScriptNames(string folder) =>
        Directory.GetFiles(Path.Combine(DatabaseFixture.DatabaseFolder, "repeatable", folder), "R__*.sql")
            .Select(f => Path.GetFileNameWithoutExtension(f)[3..])
            .Order(StringComparer.Ordinal)
            .ToArray();

    private string[] Names(string sql) => Admin.Query<string>(sql).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void All_tables_are_created() => Assert.Equal(
        ["Brands", "CatalogImportRows", "CatalogImports", "PaintEquivalencies", "PaintPackages", "PaintRecipes", "Paints",
         "RecipeIngredients", "UserFavorites", "UserPaintInventory", "Users"],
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

    // Checks that each procedure's name appears in a test file, so a new one cannot be added untested.
    [Fact]
    public void Every_stored_procedure_is_named_in_a_test()
    {
        var tests = string.Concat(Directory.GetFiles(SourceFolder(), "*Test*.cs").Select(File.ReadAllText));
        Assert.All(ScriptNames("StoredProcedures"), p => Assert.Contains($"\"{p}\"", tests));
    }

    private static string SourceFolder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
