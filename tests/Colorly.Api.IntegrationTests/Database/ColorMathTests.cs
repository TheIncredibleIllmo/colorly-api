namespace Colorly.Api.IntegrationTests.Database;

public class ColorMathTests(DatabaseFixture database) : DatabaseTest(database)
{
    [Theory]
    [InlineData(255, 255, 255, 100.0, 0.0, 0.0)]
    [InlineData(0, 0, 0, 0.0, 0.0, 0.0)]
    [InlineData(255, 0, 0, 53.24, 80.09, 67.20)]
    [InlineData(0, 255, 0, 87.73, -86.18, 83.18)]
    [InlineData(0, 0, 255, 32.30, 79.19, -107.86)]
    public void RgbToLab_converts_srgb_under_d65(int r, int g, int b, double l, double a, double bb)
    {
        var lab = Admin.QuerySingle("SELECT * FROM dbo.fn_RGBtoLAB(@r, @g, @b)", new { r, g, b });
        Assert.Equal(l, (double)lab.L, 0.02);
        Assert.Equal(a, (double)lab.A, 0.02);
        Assert.Equal(bb, (double)lab.B, 0.02);
    }
}
