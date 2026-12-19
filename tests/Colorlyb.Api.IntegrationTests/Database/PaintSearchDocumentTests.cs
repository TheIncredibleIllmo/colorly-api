namespace Colorlyb.Api.IntegrationTests.Database;

public sealed class PaintSearchDocumentTests(DatabaseFixture database) : DatabaseTest(database)
{
    [Fact]
    public void Lists_every_active_paint_with_its_brand_codes_and_printed_package_codes()
    {
        var vallejo = BrandId("vallejo");
        var varnish = UpsertPaint(vallejo, "Gloss Varnish", (255, 255, 255), "70.510", volumeMl: 17, packageCode: "70.510");
        UpsertPaint(vallejo, "Gloss Varnish", (255, 255, 255), "70.510", volumeMl: 60, packageCode: "73.510");
        var plain = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141), category: "Base");

        var documents = Query("sp_ListPaintSearchDocuments");

        Assert.Equal([varnish, plain], documents.Select(d => (int)d.Id));
        var gloss = documents.Single(d => d.Id == varnish);
        Assert.Equal(("Vallejo", "70.510", "70510"), ((string)gloss.Brand, (string)gloss.BrandCode, (string)gloss.BrandCodeNormalized));
        Assert.Equal(["70.510", "73.510"], ((string)gloss.PackageCodes).Split('\u001f').Order());
        var leadbelcher = documents.Single(d => d.Id == plain);
        Assert.Equal(("Citadel", "Base", (string?)null), ((string)leadbelcher.Brand, (string)leadbelcher.Category, (string?)leadbelcher.PackageCodes));
    }

    [Fact]
    public void Lists_only_the_paints_asked_for_and_never_a_removed_paint_or_one_of_a_removed_brand()
    {
        var kept = UpsertPaint(BrandId("vallejo"), "Kept", (1, 2, 3));
        var other = UpsertPaint(BrandId("vallejo"), "Other", (4, 5, 6));
        var removed = UpsertPaint(BrandId("citadel"), "Removed", (7, 8, 9));
        var ofRemovedBrand = UpsertPaint(BrandId("ak"), "Of a removed brand", (9, 9, 9));
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @removed", new { removed });
        Admin.Execute("UPDATE Brands SET IsDeleted = 1 WHERE Slug = 'ak'");

        Assert.Equal([kept, other], Query("sp_ListPaintSearchDocuments").Select(d => (int)d.Id));
        Assert.Equal([kept], Query("sp_ListPaintSearchDocuments", new { PaintIds = $"{kept},{removed},{ofRemovedBrand},999999" }).Select(d => (int)d.Id));
        Assert.Empty(Query("sp_ListPaintSearchDocuments", new { PaintIds = "" }));
    }
}
