namespace Colorlyb.Api.IntegrationTests.Database;

public class ColorMatchTests(DatabaseFixture database) : DatabaseTest(database)
{
    private int _red, _nearRed, _blue;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _red = UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20));
        _nearRed = UpsertPaint(BrandId("citadel"), "Near red", (202, 22, 22));
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
    }

    private List<dynamic> MatchRed(int? brandId = null, int? excludeBrandId = null, int take = 10) =>
        Query("sp_FindEquivalentPaints",
            new { RgbR = 200, RgbG = 20, RgbB = 20, TargetBrandId = brandId, ExcludeBrandId = excludeBrandId, Take = take });

    [Fact]
    public void Matches_are_ranked_by_distance()
    {
        var matches = MatchRed();

        Assert.Equal([_red, _nearRed, _blue], matches.Select(m => (int)m.PaintId));
        Assert.Equal("Imperceptible", (string)matches[0].MatchQuality);
        Assert.Equal(100, (int)matches[0].Confidence);
        Assert.Equal("#C81414", (string)matches[0].HexCode);
    }

    [Fact]
    public void A_far_color_still_comes_back_marked_as_poor_with_no_negative_confidence()
    {
        var far = MatchRed().Last();

        Assert.Equal((_blue, "PoorMatch", 0), ((int)far.PaintId, (string)far.MatchQuality, (int)far.Confidence));
    }

    [Fact]
    public void Matches_can_be_limited_to_one_brand() =>
        Assert.Equal(_nearRed, (int)MatchRed(brandId: BrandId("citadel")).Single().PaintId);

    [Fact]
    public void A_brand_can_be_left_out_and_the_count_limited()
    {
        Assert.Equal(_nearRed, (int)MatchRed(excludeBrandId: BrandId("vallejo")).Single().PaintId);
        Assert.Equal(_red, (int)MatchRed(take: 1).Single().PaintId);
    }

    [Fact]
    public void Top_equivalencies_returns_the_three_closest()
    {
        var extra = UpsertPaint(BrandId("ak"), "Extra", (90, 90, 90));
        var fourth = UpsertPaint(BrandId("ak"), "Fourth", (80, 80, 80));
        // No procedure writes equivalencies yet, so insert them directly.
        Admin.Execute("""
            INSERT INTO PaintEquivalencies (SourcePaintId, EquivalentPaintId, DeltaE)
            VALUES (@_red, @_blue, 4.5), (@_red, @_nearRed, 0.8), (@_red, @extra, 6), (@_red, @fourth, 7)
            """, new { _red, _blue, _nearRed, extra, fourth });

        var top = Query("sp_GetTopEquivalencies", new { PaintId = _red });

        Assert.Equal([_nearRed, _blue, extra], top.Select(e => (int)e.EquivalentPaintId));
        Assert.Equal(92, (int)top[0].ConfidencePercent);
    }
}
