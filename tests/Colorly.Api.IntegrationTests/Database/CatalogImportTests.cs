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

    [Fact]
    public void The_list_has_the_newest_imports_first_with_the_same_counts_as_one_import()
    {
        var older = StartImport(totalRows: 2);
        var newer = StartImport(totalRows: 3);
        Execute("sp_SaveCatalogImportRow", new { ImportId = older, RowNumber = 2, BrandName = "AK", PaintName = "Red" });
        Execute("sp_SaveCatalogImportRow", new { ImportId = older, RowNumber = 3, BrandName = "AK", PaintName = "Red", Error = "Unknown brand" });
        ImportRow(newer, 2, BrandId("vallejo"), "White", "70.951", 255);
        Cancel(newer);

        var all = Query("sp_ListCatalogImports", new { Take = 10 }).ToList();
        var one = Query("sp_ListCatalogImports", new { Take = 1 }).ToList();

        Assert.Equal([newer, older], all.Select(row => (int)row.Id));
        Assert.Equal((0, 0, 1), ((int)all[0].Succeeded, (int)all[0].Failed, (int)all[0].CancelledRows));
        Assert.Equal((1, 1), ((int)all[1].Succeeded, (int)all[1].Failed));
        Assert.NotNull((object?)all[0].CancelledAt);
        Assert.Single(one);
    }

    [Fact]
    public void Count_matches_what_the_list_can_page_through()
    {
        int Count() => App.ExecuteScalar<int>("sp_CountCatalogImports", commandType: System.Data.CommandType.StoredProcedure);

        Assert.Equal(0, Count());
        StartImport();
        StartImport();

        Assert.Equal(2, Count());
        Assert.Equal(2, Query("sp_ListCatalogImports", new { Take = 10 }).Count);
    }

    // ---- Cancelling an import ----

    private int StartImport(int totalRows = 10)
    {
        AddUser("admin");
        return (int)Query("sp_CreateCatalogImport", new { FileName = "paints.csv", TotalRows = totalRows, UserId = "admin" }).Single().ImportId;
    }

    /// <summary>What the importer does for one line: the upsert records the change, then the row is saved.</summary>
    private int? ImportRow(int import, int row, int brandId, string name, string code, int gray, decimal? volumeMl = null, string? barcode = null)
    {
        var lab = Admin.QuerySingle("SELECT * FROM dbo.fn_RGBtoLAB(@G, @G, @G)", new { G = gray });
        var id = (int?)Query("sp_UpsertPaint", new
        {
            BrandId = brandId,
            Name = name,
            BrandCode = code,
            RgbR = (short)gray,
            RgbG = (short)gray,
            RgbB = (short)gray,
            L = Math.Round((decimal)(double)lab.L, 2),
            A = Math.Round((decimal)(double)lab.A, 2),
            B = Math.Round((decimal)(double)lab.B, 2),
            HexCode = $"#{gray:X2}{gray:X2}{gray:X2}",
            VolumeMl = volumeMl,
            Barcode = barcode,
            ImportId = import,
            RowNumber = row
        }).Single().PaintId;
        Execute("sp_SaveCatalogImportRow", new { ImportId = import, RowNumber = row, BrandName = "Vallejo", PaintName = name });
        return id;
    }

    private (bool Found, bool Already, int RolledBack, List<int> Paints) Cancel(int import)
    {
        using var results = QueryMultiple("sp_CancelCatalogImport", new { ImportId = import, UserId = "admin" });
        var outcome = results.ReadSingle();
        return ((bool)outcome.Found, (bool)outcome.AlreadyCancelled, (int)outcome.RolledBackRows, results.Read<int>().ToList());
    }

    [Fact]
    public void Cancelling_deletes_the_paints_the_import_created_and_their_bottles()
    {
        var vallejo = BrandId("vallejo");
        var import = StartImport();
        var id = ImportRow(import, 2, vallejo, "White", "70.951", 255, volumeMl: 17, barcode: "8429551709514");
        ImportRow(import, 3, vallejo, "Black", "70.950", 0);

        var (found, already, rolledBack, paints) = Cancel(import);

        Assert.True(found);
        Assert.False(already);
        Assert.Equal(2, rolledBack);
        Assert.Contains(id!.Value, paints);
        Assert.Equal(0, Count("Paints"));
        Assert.Equal(0, Count("PaintPackages"));
    }

    [Fact]
    public void Cancelling_puts_back_what_the_import_changed_on_a_paint_that_was_already_there()
    {
        var vallejo = BrandId("vallejo");
        var paint = UpsertPaint(vallejo, "White", (250, 250, 250), code: "70.951", finish: "Matte", volumeMl: 17, barcode: "8429551709514");
        var import = StartImport();
        // Two lines touch the same paint: the cancel must go back to what it was before the first one.
        ImportRow(import, 2, vallejo, "Titanium White", "70.951", 255, volumeMl: 17, barcode: "8429551709514");
        ImportRow(import, 3, vallejo, "Pure White", "70.951", 240, volumeMl: 60, barcode: "8429551606011");
        Assert.Equal(2, Count("PaintPackages"));

        var (_, _, rolledBack, _) = Cancel(import);

        Assert.Equal(2, rolledBack);
        Assert.Equal(1, Count($"Paints WHERE Id = {paint} AND Name = 'White' AND RgbR = 250 AND HexCode = '#FAFAFA' AND Finish = 'Matte' AND IsDeleted = 0"));
        Assert.Equal(1, Count("PaintPackages"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 17 AND Barcode = '8429551709514'"));
    }

    [Fact]
    public void Cancelling_brings_back_a_paint_the_import_had_restored()
    {
        var vallejo = BrandId("vallejo");
        var paint = UpsertPaint(vallejo, "White", (250, 250, 250), code: "70.951");
        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {paint}");
        var import = StartImport();
        ImportRow(import, 2, vallejo, "White", "70.951", 255);
        Assert.Equal(1, Count($"Paints WHERE Id = {paint} AND IsDeleted = 0"));

        Cancel(import);

        Assert.Equal(1, Count($"Paints WHERE Id = {paint} AND IsDeleted = 1 AND RgbR = 250"));
    }

    [Fact]
    public void A_paint_a_user_already_saved_is_only_marked_deleted()
    {
        AddUser("painter");
        var vallejo = BrandId("vallejo");
        var import = StartImport();
        var id = ImportRow(import, 2, vallejo, "White", "70.951", 255, volumeMl: 17, barcode: "8429551709514")!.Value;
        Execute("sp_AddFavoritePaint", new { UserId = "painter", PaintId = id });

        Cancel(import);

        Assert.Equal(1, Count($"Paints WHERE Id = {id} AND IsDeleted = 1"));
        Assert.Equal(1, Count($"UserFavorites WHERE PaintId = {id}"));
        Assert.Equal(0, Count("PaintPackages")); // the bottle the import added is still removed
    }

    [Theory]
    [InlineData("ShoppingListItems", "INSERT INTO ShoppingListItems (UserId, PaintId, Quantity) VALUES ('painter', {0}, 1)")]
    [InlineData("ProjectStepPaints", "INSERT INTO Projects (UserId, Name) VALUES ('painter', 'Knight'); INSERT INTO ProjectSteps (ProjectId, [Order], Stage) VALUES (SCOPE_IDENTITY(), 1, 'Layer'); INSERT INTO ProjectStepPaints VALUES (SCOPE_IDENTITY(), 1, {0})")]
    public void A_paint_on_a_shopping_list_or_in_a_project_is_only_marked_deleted(string table, string use)
    {
        AddUser("painter");
        var import = StartImport();
        var id = ImportRow(import, 2, BrandId("vallejo"), "White", "70.951", 255)!.Value;
        Admin.Execute(string.Format(System.Globalization.CultureInfo.InvariantCulture, use, id));

        Cancel(import);

        Assert.Equal(1, Count($"Paints WHERE Id = {id} AND IsDeleted = 1"));
        Assert.Equal(1, Count($"{table} WHERE PaintId = {id}"));
    }

    [Fact]
    public void Undoing_an_import_forgets_the_other_barcodes_it_added_and_only_those()
    {
        var vallejo = BrandId("vallejo");
        var first = StartImport();
        ImportRow(first, 2, vallejo, "White", "70.951", 255, volumeMl: 17, barcode: "8429551709514");
        ImportRow(first, 3, vallejo, "White", "70.951", 255, volumeMl: 17, barcode: "4006381333931");
        var second = StartImport();
        ImportRow(second, 2, vallejo, "White", "70.951", 255, volumeMl: 17, barcode: "5011921187126");

        Cancel(second);
        Assert.Equal(["4006381333931"], Admin.Query<string>("SELECT Barcode FROM PaintOtherBarcodes"));
        Assert.Equal(1, Count("PaintPackages WHERE Barcode = '8429551709514'"));

        Cancel(first);
        Assert.Equal([0, 0, 0], [Count("PaintOtherBarcodes"), Count("PaintPackages"), Count("Paints")]);
    }

    [Fact]
    public void Undoing_an_import_looks_at_every_table_that_points_at_a_paint()
    {
        // A new table with a paint in it must be added to sp_CancelCatalogImport, or undoing an import fails on its foreign key.
        var tables = Admin.Query<string>("SELECT DISTINCT OBJECT_NAME(parent_object_id) FROM sys.foreign_keys WHERE referenced_object_id = OBJECT_ID('dbo.Paints')").ToList();
        var procedure = Admin.ExecuteScalar<string>("SELECT OBJECT_DEFINITION(OBJECT_ID('dbo.sp_CancelCatalogImport'))")!;

        Assert.Contains("ProjectStepPaints", tables);
        Assert.All(tables, table => Assert.Contains($"[{table}] WHERE [", procedure, StringComparison.Ordinal));
    }

    [Fact]
    public void Lines_that_arrive_after_the_cancel_do_nothing_and_are_saved_as_cancelled()
    {
        var vallejo = BrandId("vallejo");
        var import = StartImport(totalRows: 2);
        ImportRow(import, 2, vallejo, "White", "70.951", 255);
        Cancel(import);

        Assert.Null(ImportRow(import, 3, vallejo, "Black", "70.950", 0));

        Assert.Equal(0, Count("Paints"));
        using var results = QueryMultiple("sp_GetCatalogImport", new { ImportId = import });
        var summary = results.ReadSingle();
        Assert.Equal((0, 0, 2), ((int)summary.Succeeded, (int)summary.Failed, (int)summary.CancelledRows));
        Assert.Empty(results.Read());
    }

    [Fact]
    public void A_row_saved_as_a_success_after_the_cancel_counts_as_cancelled()
    {
        // The row's change was recorded, the cancel undid it, then the row was saved: it must not read as a success.
        var vallejo = BrandId("vallejo");
        var import = StartImport(totalRows: 1);
        Query("sp_UpsertPaint", new { BrandId = vallejo, Name = "White", BrandCode = "70.951", RgbR = (short)255, RgbG = (short)255, RgbB = (short)255, L = 100m, A = 0m, B = 0m, HexCode = "#FFFFFF", ImportId = import, RowNumber = 2 });
        Cancel(import);

        Execute("sp_SaveCatalogImportRow", new { ImportId = import, RowNumber = 2, BrandName = "Vallejo", PaintName = "White" });

        using var results = QueryMultiple("sp_GetCatalogImport", new { ImportId = import });
        var summary = results.ReadSingle();
        Assert.Equal((0, 0, 1), ((int)summary.Succeeded, (int)summary.Failed, (int)summary.CancelledRows));
        Assert.Equal(0, Count("Paints"));
    }

    [Fact]
    public void A_row_that_failed_before_the_cancel_stays_failed()
    {
        var import = StartImport(totalRows: 2);
        Execute("sp_SaveCatalogImportRow", new { ImportId = import, RowNumber = 2, BrandName = "Nobody", PaintName = "Blue", Error = "Unknown brand" });

        Cancel(import);

        using var results = QueryMultiple("sp_GetCatalogImport", new { ImportId = import });
        var summary = results.ReadSingle();
        Assert.Equal((0, 1, 0), ((int)summary.Succeeded, (int)summary.Failed, (int)summary.CancelledRows));
        Assert.Equal("Unknown brand", (string)results.Read().Single().Error);
    }

    [Fact]
    public void Cancelling_twice_is_harmless_and_an_unknown_import_is_not_found()
    {
        var vallejo = BrandId("vallejo");
        var import = StartImport();
        ImportRow(import, 2, vallejo, "White", "70.951", 255);
        Assert.Equal(1, Cancel(import).RolledBack);

        var second = Cancel(import);

        Assert.True(second.Already);
        Assert.Equal(1, second.RolledBack);
        Assert.Empty(second.Paints);
        Assert.False(Cancel(9999).Found);
    }
}
