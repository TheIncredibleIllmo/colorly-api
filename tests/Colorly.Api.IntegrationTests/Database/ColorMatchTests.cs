namespace Colorly.Api.IntegrationTests.Database;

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

    [Fact]
    public void Lists_the_color_of_every_paint_that_has_one_and_is_still_in_the_catalog()
    {
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @_blue", new { _blue });
        Admin.Execute("UPDATE Paints SET LabL = NULL, LabA = NULL, LabB = NULL WHERE Id = @_nearRed", new { _nearRed });

        var red = Query("sp_ListPaintColors").Single();

        Assert.Equal((_red, "Vallejo", "Red", "#C81414", (short)200), ((int)red.Id, (string)red.Brand, (string)red.Name, (string)red.HexCode, (short)red.RgbR));
        Assert.Equal(42.4, (double)red.L, 0.5);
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
