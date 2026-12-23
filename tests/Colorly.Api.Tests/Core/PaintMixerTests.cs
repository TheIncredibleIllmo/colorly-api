using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class PaintMixerTests
{
    private static Lab Mix(params ReadOnlySpan<MixPart> parts)
    {
        var (r, g, b) = PaintMixer.Mix(parts);
        return ColorMath.ToLab(r, g, b);
    }

    [Fact]
    public void One_paint_alone_keeps_its_color()
    {
        Assert.Equal((0, 0, 0), PaintMixer.Mix([new(0, 0, 0, 1)]));
        Assert.Equal((154, 17, 21), PaintMixer.Mix([new(154, 17, 21, 0.4)]));
    }

    [Fact]
    public void Mixing_a_paint_with_itself_changes_nothing_a_person_can_see() =>
        Assert.True(ColorMath.DeltaE2000(ColorMath.ToLab(120, 80, 40), Mix(new(120, 80, 40, 1), new(120, 80, 40, 3))) < 1);

    [Fact]
    public void Blue_and_yellow_give_green()
    {
        var green = Mix(new(0, 90, 190, 1), new(250, 210, 0, 1));

        Assert.InRange(green.Hue, 100, 180);
        Assert.True(green.Chroma > 15);
    }

    [Fact]
    public void White_and_black_give_a_grey_between_them_and_more_black_is_darker()
    {
        var half = Mix(new(255, 255, 255, 1), new(10, 10, 10, 1));
        var darker = Mix(new(255, 255, 255, 1), new(10, 10, 10, 3));

        Assert.InRange(half.L, 30, 80);
        Assert.InRange(half.Chroma, 0, 1);
        Assert.True(darker.L < half.L);
    }

    [Fact]
    public void The_order_of_the_paints_does_not_matter() =>
        Assert.Equal(
            PaintMixer.Mix([new(200, 20, 20, 2), new(240, 230, 200, 1)]),
            PaintMixer.Mix([new(240, 230, 200, 1), new(200, 20, 20, 2)]));

    [Fact]
    public void A_mix_of_nothing_is_a_mistake() =>
        Assert.Throws<ArgumentException>(() => PaintMixer.Mix([]));
}
