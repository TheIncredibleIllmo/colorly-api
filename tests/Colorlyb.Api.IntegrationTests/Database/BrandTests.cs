namespace Colorlyb.Api.IntegrationTests.Database;

public sealed class BrandTests(DatabaseFixture database) : DatabaseTest(database)
{
    private dynamic Write(string procedure, object args)
    {
        using var results = QueryMultiple(procedure, args);
        var written = results.ReadSingle();
        written.RenamedPaints = results.IsConsumed ? new List<int>() : results.Read<int>().ToList();
        return written;
    }

    private dynamic Brand(int id) => Query("sp_GetBrandById", new { BrandId = id }).Single();

    [Fact]
    public void A_new_brand_is_added_and_names_and_slugs_stay_unique()
    {
        var created = Write("sp_CreateBrand", new { Name = "Two Thin Coats", Slug = "two-thin-coats", LogoUrl = (string?)null });

        Assert.Equal("Ok", (string)created.Outcome);
        var brand = Brand((int)created.BrandId);
        Assert.Equal(("Two Thin Coats", "two-thin-coats", true), ((string)brand.Name, (string)brand.Slug, (bool)brand.IsActive));
        Assert.Equal("NameTaken", (string)Write("sp_CreateBrand", new { Name = "VALLEJO", Slug = "other", LogoUrl = (string?)null }).Outcome);
        Assert.Equal("SlugTaken", (string)Write("sp_CreateBrand", new { Name = "Other", Slug = "vallejo", LogoUrl = (string?)null }).Outcome);
    }

    [Fact]
    public void An_edit_reports_the_paints_to_reindex_only_when_the_name_changes()
    {
        var vallejo = BrandId("vallejo");
        var red = UpsertPaint(vallejo, "Red", (200, 20, 20));

        var sameName = Write("sp_UpdateBrand", new { BrandId = vallejo, Name = "Vallejo", Slug = "vallejo", LogoUrl = "https://logos.test/v.png", IsActive = true });
        var renamed = Write("sp_UpdateBrand", new { BrandId = vallejo, Name = "Acrylicos Vallejo", Slug = "vallejo", LogoUrl = "https://logos.test/v.png", IsActive = false });

        Assert.Equal("Ok", (string)sameName.Outcome);
        Assert.Empty((List<int>)sameName.RenamedPaints);
        Assert.Equal([red], (List<int>)renamed.RenamedPaints);
        var brand = Brand(vallejo);
        Assert.Equal(("Acrylicos Vallejo", "https://logos.test/v.png", false), ((string)brand.Name, (string)brand.LogoUrl, (bool)brand.IsActive));
    }

    [Fact]
    public void An_edit_refuses_a_name_or_slug_another_brand_has_and_a_brand_that_does_not_exist()
    {
        var vallejo = BrandId("vallejo");

        Assert.Equal("NameTaken", (string)Write("sp_UpdateBrand", new { BrandId = vallejo, Name = "Citadel", Slug = "vallejo", LogoUrl = (string?)null, IsActive = true }).Outcome);
        Assert.Equal("SlugTaken", (string)Write("sp_UpdateBrand", new { BrandId = vallejo, Name = "Vallejo", Slug = "citadel", LogoUrl = (string?)null, IsActive = true }).Outcome);
        Assert.Equal("NotFound", (string)Write("sp_UpdateBrand", new { BrandId = 999999, Name = "X", Slug = "x", LogoUrl = (string?)null, IsActive = true }).Outcome);
        Assert.Equal("Vallejo", (string)Brand(vallejo).Name);
    }

    [Fact]
    public void A_logo_address_is_set_on_an_existing_brand_only()
    {
        var vallejo = BrandId("vallejo");

        Assert.Equal(1, (int)Query("sp_SetBrandLogo", new { BrandId = vallejo, LogoUrl = "https://blobs.test/brand-logos/1/a.webp" }).Single().Updated);
        Assert.Equal(0, (int)Query("sp_SetBrandLogo", new { BrandId = 999999, LogoUrl = "https://blobs.test/x.webp" }).Single().Updated);
        Assert.Equal("https://blobs.test/brand-logos/1/a.webp", (string)Brand(vallejo).LogoUrl);
    }
}
