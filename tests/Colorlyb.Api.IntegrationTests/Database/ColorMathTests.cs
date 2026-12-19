using System.Globalization;

namespace Colorlyb.Api.IntegrationTests.Database;

public class ColorMathTests(DatabaseFixture database) : DatabaseTest(database)
{
    // Published CIEDE2000 test data (Sharma, Wu & Dalal, 2005): L1 a1 b1 L2 a2 b2 expected.
    private static IEnumerable<double[]> ReferencePairs() =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", "ciede2000testdata.txt"))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Split('\t', StringSplitOptions.RemoveEmptyEntries)
                .Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray());

    [Fact]
    public void DeltaE2000_matches_all_34_reference_pairs()
    {
        var pairs = ReferencePairs().ToList();
        Assert.Equal(34, pairs.Count);
        Assert.All(pairs, p =>
        {
            var actual = Admin.ExecuteScalar<double>("SELECT dbo.fn_DeltaE2000(@L1, @a1, @b1, @L2, @a2, @b2)",
                new { L1 = p[0], a1 = p[1], b1 = p[2], L2 = p[3], a2 = p[4], b2 = p[5] });
            Assert.Equal(p[6], actual, 0.00005);
        });
    }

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
