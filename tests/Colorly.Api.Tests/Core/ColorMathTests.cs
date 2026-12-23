using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class ColorMathTests
{
    [Theory] // the same values ColorMathTests in the integration tests hold the SQL function to
    [InlineData(255, 255, 255, 100.0, 0.0, 0.0)]
    [InlineData(0, 0, 0, 0.0, 0.0, 0.0)]
    [InlineData(255, 0, 0, 53.24, 80.09, 67.20)]
    [InlineData(0, 255, 0, 87.73, -86.18, 83.18)]
    [InlineData(0, 0, 255, 32.30, 79.19, -107.86)]
    public void Rgb_becomes_lab_under_d65(int r, int g, int b, double l, double a, double bb)
    {
        var lab = ColorMath.ToLab(r, g, b);

        Assert.Equal(l, lab.L, 0.02);
        Assert.Equal(a, lab.A, 0.02);
        Assert.Equal(bb, lab.B, 0.02);
    }

    [Theory] // published CIEDE2000 pairs (Sharma, Wu & Dalal, 2005); the integration tests check all 34 against both copies
    [InlineData(50, 2.6772, -79.7751, 50, 0, -82.7485, 2.0425)]
    [InlineData(50, 0, 0, 50, -1, 2, 2.3669)]
    [InlineData(50, 2.49, -0.001, 50, -2.49, 0.0011, 7.2195)]
    [InlineData(50, 2.5, 0, 73, 25, -18, 27.1492)]
    [InlineData(2.0776, 0.0795, -1.135, 0.9033, -0.0636, -0.5514, 0.9082)]
    public void DeltaE_matches_the_published_values(double l1, double a1, double b1, double l2, double a2, double b2, double expected) =>
        Assert.Equal(expected, ColorMath.DeltaE2000(new(l1, a1, b1), new(l2, a2, b2)), 0.00005);

    [Theory]
    [InlineData(154, 17, 21)]
    [InlineData(20, 30, 200)]
    [InlineData(128, 128, 128)]
    [InlineData(255, 255, 255)]
    [InlineData(0, 0, 0)]
    public void A_screen_color_survives_the_round_trip(int r, int g, int b) =>
        Assert.Equal(HexColor.Format(r, g, b), ColorMath.ToHex(ColorMath.ToLab(r, g, b)));

    [Fact]
    public void A_color_no_screen_can_show_is_cut_to_one_it_can() =>
        Assert.Matches("^#[0-9A-F]{6}$", ColorMath.ToHex(new(50, 150, -150)));
}
