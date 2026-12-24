using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class PainterWheelTests
{
    private static string Turn(string hex, double degrees)
    {
        Assert.True(HexColor.TryParse(hex, out var r, out var g, out var b));
        var (tr, tg, tb) = PainterWheel.Turn(r, g, b, degrees);
        return HexColor.Format(tr, tg, tb);
    }

    // The same values are in colorly-web (src/features/color-wheel/lib/painterWheel.test.ts): both draw the same wheel.
    [Theory]
    [InlineData("#FF0000", "#00FF4C", "#FFFF00", "#0099FF")]
    [InlineData("#FFFF00", "#7300FF", "#0099FF", "#FF0000")]
    [InlineData("#0000FF", "#FFD500", "#FF5600", "#2AFF00")]
    [InlineData("#9A1115", "#119A38", "#9A9911", "#11659A")]
    [InlineData("#005ABE", "#BE7700", "#BE0D00", "#9CBE00")]
    [InlineData("#C8A078", "#78B3C8", "#78C886", "#9178C8")]
    [InlineData("#808080", "#808080", "#808080", "#808080")]
    [InlineData("#000000", "#000000", "#000000", "#000000")]
    public void The_opposite_and_the_two_thirds_of_a_color(string hex, string opposite, string third, string twoThirds) =>
        Assert.Equal([opposite, third, twoThirds], [Turn(hex, 180), Turn(hex, 120), Turn(hex, 240)]);

    [Fact]
    public void A_whole_turn_and_a_turn_back_give_the_same_color()
    {
        foreach (var hex in new[] { "#9A1115", "#F3C46B", "#0D3B2E", "#7300FF" })
        {
            Assert.Equal(hex, Turn(hex, 360));
            Assert.Equal(hex, Turn(hex, -360));
        }
    }

    [Fact]
    public void Every_hue_goes_to_the_wheel_and_back()
    {
        for (var hue = 0; hue < 360; hue++)
            Assert.Equal(hue, PainterWheel.ToScreenHue(PainterWheel.FromScreenHue(hue)), 0.0001);
    }
}
