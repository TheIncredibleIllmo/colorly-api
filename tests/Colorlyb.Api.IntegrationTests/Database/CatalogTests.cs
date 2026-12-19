namespace Colorlyb.Api.IntegrationTests.Database;

public class CatalogTests(DatabaseFixture database) : DatabaseTest(database)
{
    [Fact]
    public void Brands_are_seeded_and_listed_by_name() => Assert.Equal(
        ["AK", "Citadel", "Green Stuff World", "Monument", "Vallejo"],
        Query("sp_ListBrands").Select(b => (string)b.Name));

    [Fact]
    public void Inactive_brands_are_listed_only_on_request()
    {
        Admin.Execute("UPDATE Brands SET IsActive = 0 WHERE Slug = 'ak'");

        Assert.Equal(4, Query("sp_ListBrands").Count);
        Assert.Equal(5, Query("sp_ListBrands", new { ActiveOnly = false }).Count);
    }

    [Fact]
    public void Brand_categories_are_distinct_sorted_and_only_from_paints_still_in_the_catalog()
    {
        var vallejo = BrandId("vallejo");
        UpsertPaint(vallejo, "White", (255, 255, 255), code: "70.951", category: "Model Color");
        UpsertPaint(vallejo, "Black", (0, 0, 0), code: "70.950", category: "Model Color");
        UpsertPaint(vallejo, "Clear", (250, 250, 250), code: "72.002", category: "Inks");
        UpsertPaint(vallejo, "Plain", (1, 2, 3), code: "99.1");
        var gone = UpsertPaint(vallejo, "Old", (1, 1, 1), code: "1", category: "Retired Range");
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @gone", new { gone });

        Assert.Equal(["Inks", "Model Color"],
            Query("sp_ListBrandCategories", new { BrandId = vallejo }).Select(c => (string)c.Category));
        Assert.Empty(Query("sp_ListBrandCategories", new { BrandId = BrandId("citadel") }));
    }

    [Fact]
    public void Upsert_matches_on_the_normalized_brand_code()
    {
        var vallejo = BrandId("vallejo");
        var first = UpsertPaint(vallejo, "Red", (200, 20, 20), code: "70.951");
        var second = UpsertPaint(vallejo, "Red renamed", (200, 20, 20), code: "70 951");

        Assert.Equal(first, second);
        Assert.Equal(1, Count("Paints"));
    }

    [Fact]
    public void Upsert_matches_on_name_when_there_is_no_code()
    {
        var vallejo = BrandId("vallejo");

        Assert.Equal(UpsertPaint(vallejo, "Blue", (20, 30, 200)), UpsertPaint(vallejo, "Blue", (25, 35, 205)));
    }

    [Fact]
    public void Upsert_stores_the_category_and_a_blank_one_does_not_erase_it()
    {
        var vallejo = BrandId("vallejo");
        var id = UpsertPaint(vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        Assert.Equal(id, UpsertPaint(vallejo, "White", (255, 255, 255), "70.951"));

        Assert.Equal(1, Count("Paints WHERE Category = 'Model Color'"));
        Assert.Equal(id, UpsertPaint(vallejo, "White", (255, 255, 255), "70.951", category: "Game Color"));
        Assert.Equal(1, Count("Paints WHERE Category = 'Game Color'"));
    }

    [Fact]
    public void Paints_with_the_same_name_and_different_codes_live_in_different_categories()
    {
        var vallejo = BrandId("vallejo");

        var model = UpsertPaint(vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        var game = UpsertPaint(vallejo, "White", (250, 250, 250), "72.001", category: "Game Color");

        Assert.NotEqual(model, game);
        Assert.Equal(2, Count("Paints WHERE Name = 'White'"));
    }

    [Fact]
    public void Without_a_code_a_paint_is_found_by_brand_category_and_name()
    {
        var vallejo = BrandId("vallejo");

        var model = UpsertPaint(vallejo, "Black", (0, 0, 0), category: "Model Color");
        var game = UpsertPaint(vallejo, "Black", (5, 5, 5), category: "Game Color");
        var none = UpsertPaint(vallejo, "Black", (9, 9, 9));

        Assert.Equal(3, new[] { model, game, none }.Distinct().Count());
        Assert.Equal(model, UpsertPaint(vallejo, "Black", (1, 1, 1), category: "model color")); // the collation ignores case
        Assert.Equal(none, UpsertPaint(vallejo, "Black", (8, 8, 8)));                          // blank only meets blank
        Assert.Equal(3, Count("Paints"));
    }

    [Fact]
    public void Upsert_does_not_erase_stored_values_with_blanks()
    {
        var vallejo = BrandId("vallejo");
        UpsertPaint(vallejo, "Red", (200, 20, 20), "70.951", "0000000000017", "Matt");
        UpsertPaint(vallejo, "Red", (200, 20, 20), "70.951");

        Assert.Equal(1, Count("Paints p JOIN PaintPackages pk ON pk.PaintId = p.Id WHERE pk.Barcode = '0000000000017' AND p.Finish = 'Matt'"));
    }

    [Fact]
    public void Upsert_rejects_a_duplicate_barcode_and_saves_nothing()
    {
        UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20), "1", "0000000000017");

        Assert.Equal(2601, SqlError(() => UpsertPaint(BrandId("ak"), "Other", (1, 2, 3), "2", "0000000000017")));
        Assert.Equal(1, Count("Paints"));
        Assert.Equal(1, Count("PaintPackages"));
    }

    [Fact]
    public void Removed_paint_leaves_reads_and_upsert_restores_it()
    {
        var vallejo = BrandId("vallejo");
        var paint = UpsertPaint(vallejo, "Red", (200, 20, 20));
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @paint", new { paint });

        Assert.Empty(Query("sp_GetPaintById", new { PaintId = paint }));
        Assert.Empty(Query("sp_ListPaints"));

        Assert.Equal(paint, UpsertPaint(vallejo, "Red", (200, 20, 20)));
        Assert.Equal("Vallejo", (string)Query("sp_GetPaintById", new { PaintId = paint }).Single().Brand);
    }

    [Fact]
    public void ListPaints_pages_in_id_order()
    {
        var vallejo = BrandId("vallejo");
        var ids = new[] { "A", "B", "C" }.Select(n => UpsertPaint(vallejo, n, (10, 10, 10))).ToArray();

        Assert.Equal(ids[1], (int)Query("sp_ListPaints", new { Skip = 1, Take = 1 }).Single().Id);
    }
}
