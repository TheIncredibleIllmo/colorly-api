namespace Colorly.Api.IntegrationTests.Database;

public class CatalogImportTests(DatabaseFixture database) : DatabaseTest(database)
{
    [Fact]
    public void Summary_counts_rows_once_and_lists_only_the_failed_ones()
    {
        AddUser("admin");
        var import = (int)Query("sp_CreateCatalogImport", new { FileName = "paints.csv", TotalRows = 3, UserId = "admin" })
            .Single().ImportId;
        void Save(int row, string? error = null) =>
            Execute("sp_SaveCatalogImportRow", new { ImportId = import, RowNumber = row, BrandName = "AK", PaintName = "Red", Error = error });

        Save(2);
        Save(3, "Unknown brand");
        Save(3, "Unknown brand"); // a redelivered message must not count twice
        Save(4);

        using var results = QueryMultiple("sp_GetCatalogImport", new { ImportId = import });
        var summary = results.ReadSingle();
        var failed = results.Read().Single();
        Assert.Equal(2, (int)summary.Succeeded);
        Assert.Equal(1, (int)summary.Failed);
        Assert.Equal(3, (int)failed.RowNumber);
        Assert.Equal("Unknown brand", (string)failed.Error);
    }
}
