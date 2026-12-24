using Colorly.Api.Common.Colors;
using Colorly.Core;

namespace Colorly.Api.Tests.Common;

public class CatalogColorsTests
{
    private static CatalogColor Paint(int id, int r, int g, int b)
    {
        var lab = ColorMath.ToLab(r, g, b);
        return new() { Id = id, Name = $"Paint {id}", HexCode = HexColor.Format(r, g, b), L = lab.L, A = lab.A, B = lab.B };
    }

    private static readonly CatalogColor[] Catalog = [Paint(3, 20, 30, 200), Paint(2, 202, 22, 22), Paint(1, 200, 20, 20), Paint(4, 200, 20, 20)];

    [Fact]
    public void The_closest_come_first_and_equal_ones_in_order_of_id() =>
        Assert.Equal([1, 4, 2, 3], CatalogColors.Nearest(Catalog, ColorMath.ToLab(200, 20, 20), 10).Select(match => match.PaintId));

    [Fact]
    public void Only_the_number_asked_for_comes_back() =>
        Assert.Equal(1, Assert.Single(CatalogColors.Nearest(Catalog, ColorMath.ToLab(200, 20, 20), 1)).PaintId);

    [Fact]
    public void The_same_color_is_a_full_match_and_a_far_one_is_poor_without_a_negative_confidence()
    {
        var matches = CatalogColors.Nearest(Catalog, ColorMath.ToLab(200, 20, 20), 10);

        Assert.Equal(("Imperceptible", 100), (matches[0].MatchQuality, matches[0].Confidence));
        Assert.Equal(("PoorMatch", 0), (matches[^1].MatchQuality, matches[^1].Confidence));
    }
}
