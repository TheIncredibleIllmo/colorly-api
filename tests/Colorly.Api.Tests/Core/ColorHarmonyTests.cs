using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class ColorHarmonyTests
{
    [Fact]
    public void A_red_gets_a_shadow_a_highlight_its_opposite_and_two_triadic_colors()
    {
        var red = ColorMath.ToLab(154, 17, 21);

        var harmonies = ColorHarmony.For(red);

        Assert.Equal(["Shadow", "Highlight", "Complementary", "Triadic", "Triadic"], harmonies.Select(h => h.Kind));
        Assert.Equal(red.L - 15, harmonies[0].Target.L, 0.001);
        Assert.Equal(red.L + 15, harmonies[1].Target.L, 0.001);
        Assert.Equal((red.Hue + 180) % 360, harmonies[2].Target.Hue, 0.001);
        Assert.All(harmonies, h => Assert.Equal(red.Chroma, h.Target.Chroma, 0.001));
    }

    [Fact]
    public void The_shadow_turns_cooler_and_the_highlight_warmer_the_short_way_round()
    {
        var red = Lab.FromHue(40, 60, 30);

        var harmonies = ColorHarmony.For(red);

        Assert.Equal(20, harmonies[0].Target.Hue, 0.001); // toward blue, through magenta
        Assert.Equal(40, harmonies[1].Target.Hue, 0.001); // toward yellow
    }

    [Fact]
    public void A_grey_has_no_opposite() =>
        Assert.Equal(["Shadow", "Highlight"], ColorHarmony.For(ColorMath.ToLab(128, 128, 128)).Select(h => h.Kind));

    [Fact]
    public void Black_and_white_stay_inside_the_range()
    {
        Assert.Equal(0, ColorHarmony.For(ColorMath.ToLab(0, 0, 0))[0].Target.L, 0.001);
        Assert.Equal(100, ColorHarmony.For(ColorMath.ToLab(255, 255, 255))[1].Target.L, 0.001);
    }
}
