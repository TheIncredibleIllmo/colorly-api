using System.Globalization;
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

    [Fact]
    public void DeltaE_matches_all_34_published_pairs()
    {
        // Sharma, Wu & Dalal, 2005: L1 a1 b1 L2 a2 b2 expected.
        var pairs = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", "ciede2000testdata.txt"))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Split('\t', StringSplitOptions.RemoveEmptyEntries).Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray())
            .ToList();

        Assert.Equal(34, pairs.Count);
        Assert.All(pairs, p => Assert.Equal(p[6], ColorMath.DeltaE2000(new(p[0], p[1], p[2]), new(p[3], p[4], p[5])), 0.00005));
    }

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
