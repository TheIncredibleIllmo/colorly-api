using Colorlyb.Core;

namespace Colorlyb.Api.Tests.Core;

public class HexColorTests
{
    [Theory]
    [InlineData("#FFFFFF", 255, 255, 255)]
    [InlineData("#000000", 0, 0, 0)]
    [InlineData("#1a2B3c", 26, 43, 60)]
    public void TryParse_reads_a_hex_color(string hex, int r, int g, int b)
    {
        Assert.True(HexColor.TryParse(hex, out var red, out var green, out var blue));
        Assert.Equal((r, g, b), (red, green, blue));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("FFFFFF")]   // no #
    [InlineData("#FFF")]     // short form is not accepted
    [InlineData("#FFFFFFF")] // too long
    [InlineData("#GG0000")]
    [InlineData("#FF00ZZ")]
    public void TryParse_rejects_anything_else(string? hex) =>
        Assert.False(HexColor.TryParse(hex, out _, out _, out _));

    [Theory]
    [InlineData(255, 255, 255, "#FFFFFF")]
    [InlineData(0, 0, 0, "#000000")]
    [InlineData(1, 10, 160, "#010AA0")]
    public void Format_writes_upper_case_hex(int r, int g, int b, string expected) =>
        Assert.Equal(expected, HexColor.Format(r, g, b));
}
