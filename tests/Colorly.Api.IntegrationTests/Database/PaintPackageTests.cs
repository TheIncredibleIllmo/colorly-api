using Colorly.Core;

namespace Colorly.Api.IntegrationTests.Database;

public sealed class PaintPackageTests(DatabaseFixture database) : DatabaseTest(database)
{
    private int _vallejo;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _vallejo = BrandId("vallejo");
    }

    [Theory] // the examples Vallejo's barcode guide lists
    [InlineData("70.951", "8429551709514")]
    [InlineData("71.001", "8429551710015")]
    [InlineData("72.001", "8429551720014")]
    [InlineData("72.401", "8429551724012")]
    [InlineData("72.600", "8429551726009")]
    [InlineData("76.001", "8429551760010")]
    [InlineData("70.602", "8429551706025")]
    [InlineData("73.602", "8429551736022")]
    [InlineData("74.602", "8429551746021")]
    public void Vallejos_formula_builds_the_barcode_from_the_code(string code, string expected)
    {
        Assert.Equal(expected, VallejoBarcodes.FromCode(code));
        Assert.Equal(expected, Gtin.Normalize(expected)); // and it is a valid EAN-13
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("70951")]
    [InlineData("AK11001")]
    [InlineData("7.951")]
    public void A_code_not_shaped_like_70_951_gives_no_barcode(string? code) => Assert.Null(VallejoBarcodes.FromCode(code));

    [Fact]
    public void One_paint_keeps_a_bottle_per_size_and_a_line_never_touches_the_others()
    {
        var primer = UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551706025", volumeMl: 17);
        Assert.Equal(primer, UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551736022", volumeMl: 60, packageCode: "73.602"));
        Assert.Equal(primer, UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", volumeMl: 17)); // blank keeps the barcode

        Assert.Equal(1, Count("Paints"));
        Assert.Equal(2, Count("PaintPackages"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 17 AND Barcode = '8429551706025' AND PackageCode IS NULL"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 60 AND Barcode = '8429551736022' AND PackageCode = '73.602'"));
    }

    [Fact]
    public void A_scanned_barcode_says_which_bottle_it_is()
    {
        UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551706025", volumeMl: 17);
        UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551736022", volumeMl: 60, packageCode: "73.602");

        var found = Query("sp_FindPaintByBarcode", new { Barcode = "8429551736022" }).Single();

        Assert.Equal((60m, "73.602", "70.602"), ((decimal)found.MatchedVolumeMl, (string)found.MatchedPackageCode, (string)found.BrandCode));
    }

    [Fact]
    public void The_code_printed_on_a_bottle_finds_the_paint_and_the_brand_code_finds_every_bottle()
    {
        var primer = UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551706025", volumeMl: 17);
        UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551736022", volumeMl: 60, packageCode: "73.602");
        UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551746021", volumeMl: 250, packageCode: "74.602");

        List<dynamic> Find(params string[] codes)
        {
            var table = new System.Data.DataTable();
            table.Columns.Add("Code", typeof(string));
            foreach (var code in codes)
                table.Rows.Add(code);
            return Query("sp_FindPaintsByBrandCode", new { Codes = Dapper.SqlMapper.AsTableValuedParameter(table, "dbo.CodeListTableType") });
        }

        var printed = Assert.Single(Find("73602"));
        Assert.Equal((primer, 60m, "73.602"), ((int)printed.Id, (decimal)printed.MatchedVolumeMl, (string)printed.MatchedPackageCode));

        var own = Find("70602");
        Assert.Equal(primer, (int)Assert.Single(own).Id);
        Assert.Null(own[0].MatchedVolumeMl); // the paint matched, no bottle in particular

        Assert.Equal(2, Find("73602", "74602").Count); // two bottles of one paint are two answers, each with its size
    }

    [Fact]
    public void A_derived_barcode_fills_a_gap_but_never_replaces_a_real_one_and_a_real_one_replaces_it()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "8429551709514", volumeMl: 17, barcodeDerived: true);
        Assert.Equal(1, Count("PaintPackages WHERE Barcode = '8429551709514' AND BarcodeDerived = 1"));

        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "0000000000017", volumeMl: 17); // read from the bottle
        Assert.Equal(1, Count("PaintPackages WHERE Barcode = '0000000000017' AND BarcodeDerived = 0"));

        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "8429551709514", volumeMl: 17, barcodeDerived: true);
        Assert.Equal(1, Count("PaintPackages WHERE Barcode = '0000000000017' AND BarcodeDerived = 0")); // the real one stays
    }

    [Fact]
    public void A_derived_barcode_another_paint_already_has_is_dropped_and_the_line_still_imports()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "8429551709514");

        UpsertPaint(_vallejo, "Other", (1, 2, 3), "70.952", "8429551709514", volumeMl: 17, barcodeDerived: true);

        Assert.Equal(2, Count("Paints"));
        Assert.Equal(1, Count("PaintPackages WHERE Barcode = '8429551709514'"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 17 AND Barcode IS NULL"));
    }

    [Fact]
    public void A_bottle_cannot_have_a_size_of_zero_and_a_paint_cannot_have_two_bottles_of_one_size()
    {
        var paint = UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", volumeMl: 17);

        Assert.Equal(547, SqlError(() => Admin.Execute("INSERT INTO PaintPackages (PaintId, VolumeMl) VALUES (@paint, 0)", new { paint })));
        Assert.Equal(2601, SqlError(() => Admin.Execute("INSERT INTO PaintPackages (PaintId, VolumeMl) VALUES (@paint, 17)", new { paint })));
    }

    [Fact]
    public void A_paints_bottles_are_listed_smallest_first_with_the_unsized_one_before_them()
    {
        var paint = UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551746021", volumeMl: 250, packageCode: "74.602");
        UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "8429551706025", volumeMl: 17);
        UpsertPaint(_vallejo, "Black Primer", (0, 0, 0), "70.602", "0000000000017", volumeMl: 60);
        Admin.Execute("INSERT INTO PaintPackages (PaintId) VALUES (@paint)", new { paint });

        var bottles = Query("sp_ListPaintPackages", new { PaintId = paint });

        Assert.Equal([(decimal?)null, 17m, 60m, 250m], bottles.Select(bottle => (decimal?)bottle.VolumeMl));
        Assert.Empty(Query("sp_ListPaintPackages", new { PaintId = 0 }));
    }

    [Fact]
    public void A_removed_paints_bottles_are_not_found()
    {
        var paint = UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "8429551709514");
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @paint", new { paint });

        Assert.Empty(Query("sp_FindPaintByBarcode", new { Barcode = "8429551709514" }));
    }

    [Fact]
    public void A_second_real_barcode_for_a_bottle_is_kept_next_to_the_first()
    {
        var paint = UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "8429551709514", volumeMl: 17);
        for (var again = 0; again < 2; again++) // importing the same line twice changes nothing
            UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "4006381333931", volumeMl: 17);

        using var bottles = QueryMultiple("sp_ListPaintPackages", new { PaintId = paint });
        Assert.Equal("8429551709514", (string)bottles.Read().Single().Barcode);
        Assert.Equal(["4006381333931"], bottles.Read<string>());

        var found = Query("sp_FindPaintByBarcode", new { Barcode = "4006381333931" }).Single();
        Assert.Equal((paint, 17m), ((int)found.Id, (decimal)found.MatchedVolumeMl));
    }

    [Fact]
    public void A_barcode_belongs_to_one_paint_even_as_an_older_one()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "8429551709514", volumeMl: 17);
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", "4006381333931", volumeMl: 17);

        Assert.Equal(50409, SqlError(() => UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950", "4006381333931", volumeMl: 17)));
        UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950", "4006381333931", volumeMl: 17, barcodeDerived: true); // a computed one is dropped

        Assert.Equal(1, Count("PaintPackages WHERE Barcode IS NULL"));
        Assert.Equal(1, Count("PaintOtherBarcodes"));
    }
}
