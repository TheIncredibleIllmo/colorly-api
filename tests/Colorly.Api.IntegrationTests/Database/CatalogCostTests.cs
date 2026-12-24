using System.Data;

namespace Colorly.Api.IntegrationTests.Database;

/// <summary>
/// The catalog's reads against a catalog of real size. The other tests use a handful of paints on a fast SQL Server, where a
/// list that took 11 seconds in Azure looked fine. Pages read say the same on any machine, unlike time: each procedure gets a
/// budget (the old list read 13,500 to 19,000 pages here), so a lookup without an index or a search that visits everything twice fails here.
/// </summary>
public sealed class CatalogCostTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const int Paints = 3000;
    private const string Me = "painter";

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        AddUser(Me);
        // Written straight to the tables: one procedure call for each paint would take most of the test run.
        await Admin.ExecuteAsync("""
            WITH n AS (SELECT TOP (@Paints) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_columns a CROSS JOIN sys.all_columns b)
            INSERT INTO Paints (BrandId, Name, NameEs, RgbR, RgbG, RgbB, LabL, LabA, LabB, HexCode, BrandCode, Category, Finish, CreatedAt)
            SELECT 1 + i % 5, CONCAT('Paint ', i), CONCAT('Pintura ', i), i % 256, i * 7 % 256, i * 13 % 256,
                   lab.L, lab.A, lab.B, '#' + FORMAT(i % 256, 'X2') + FORMAT(i * 7 % 256, 'X2') + FORMAT(i * 13 % 256, 'X2'),
                   CONCAT(70 + i % 5, '.', 1000 + i), CONCAT('Range ', i % 12), 'Matte', DATEADD(SECOND, i, '2026-01-01')
            FROM n CROSS APPLY dbo.fn_RGBtoLAB(i % 256, i * 7 % 256, i * 13 % 256) lab;

            INSERT INTO PaintPackages (PaintId, VolumeMl, Barcode, PackageCode)
            SELECT Id, 17, RIGHT(CONCAT('0000000000000', Id), 13), CONCAT('P', Id) FROM Paints;
            INSERT INTO UserFavorites (UserId, PaintId) SELECT TOP (200) @Me, Id FROM Paints ORDER BY Id;
            INSERT INTO UserPaintInventory (UserId, PaintId) SELECT TOP (300) @Me, Id FROM Paints ORDER BY Id DESC;
            UPDATE STATISTICS Paints; UPDATE STATISTICS PaintPackages;
            """, new { Paints, Me });
    }

    /// <summary>Pages read by the procedure's last run; the first run compiles it, which reads system tables too.</summary>
    private long PagesRead(string procedure, object args)
    {
        for (var run = 0; run < 2; run++)
            using (var results = QueryMultiple(procedure, args))
                while (!results.IsConsumed)
                    _ = results.Read().Count();
        return Admin.ExecuteScalar<long>(
            "SELECT last_logical_reads FROM sys.dm_exec_procedure_stats WHERE database_id = DB_ID() AND object_id = OBJECT_ID(@procedure)",
            new { procedure = "dbo." + procedure });
    }

    private static object Codes(params string[] codes)
    {
        var table = new DataTable();
        table.Columns.Add("Code", typeof(string));
        foreach (var code in codes)
            table.Rows.Add(code);
        return new { Codes = table.AsTableValuedParameter("dbo.CodeListTableType"), UserId = Me };
    }

    public static TheoryData<string, object, int> Reads() => new()
    {
        { "sp_ListPaints", new { Skip = 0, Take = 20, Sort = 0 }, 2500 },
        { "sp_ListPaints", new { Skip = 0, Take = 25, Sort = 4 }, 2500 },                      // Admin > Paints
        { "sp_ListPaints", new { Skip = 2500, Take = 20, Sort = 3, Reverse = true }, 2500 },   // a far page
        { "sp_ListPaints", new { Skip = 0, Take = 25, Sort = 5 }, 2500 },                      // by barcode
        { "sp_ListPaints", new { Skip = 0, Take = 20, Q = "aint 12", UserId = Me }, 2500 },
        { "sp_ListPaints", new { Skip = 0, Take = 20, UserId = Me, Owned = true }, 9000 }, // looks each paint up in the person's own (small) list
        { "sp_ListFavoritePaints", new { UserId = Me, Skip = 0, Take = 20 }, 2500 },
        { "sp_ListInventory", new { UserId = Me, Skip = 0, Take = 50 }, 2500 }, // a few pages for each of the 300 paints owned
        { "sp_ListPaintColors", new { }, 1000 },
        { "sp_ListMixCandidates", new { UserId = Me, RgbR = 90, RgbG = 80, RgbB = 70 }, 2500 },
        { "sp_ListExploreBrands", new { }, 300 },
        { "sp_ListExploreCategories", new { BrandId = 2 }, 300 },
        { "sp_FindPaintByBarcode", new { Barcode = "0000000000042" }, 40 },
        { "sp_FindPaintsByBrandCode", Codes("701005", "P77"), 100 },
        { "sp_GetPaintFlags", new { UserId = Me, PaintIds = "1,2,3,4,5,6,7,8,9,10" }, 100 },
    };

    [Theory(DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Reads))]
    public void A_read_of_a_full_catalog_stays_within_its_budget(string procedure, object args, int budget)
    {
        var pages = PagesRead(procedure, args);

        TestContext.Current.TestOutputHelper?.WriteLine($"{procedure}: {pages} pages (budget {budget})");
        Assert.InRange(pages, 1, budget);
    }
}
