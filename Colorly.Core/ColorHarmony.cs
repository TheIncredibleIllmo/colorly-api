namespace Colorly.Core;

/// <summary>A color to put next to the base one, and the same color as a screen shows it.</summary>
public sealed record HarmonyColor(string Kind, Lab Target, string Hex);

/// <summary>The colors a painter puts next to a base color. Each is a target; the catalog then gives the closest paints.</summary>
public static class ColorHarmony
{
    /// <summary>Below this strength a color is a grey: it has no hue to turn, so it has no opposite.</summary>
    private const double GreyChroma = 8;

    private const double LightnessStep = 15, TemperatureStep = 10;
    private const double WarmHue = 90, CoolHue = 280;

    /// <summary>
    /// Shadow and highlight always; complementary and the two triadic colors, on the <see cref="PainterWheel"/>, when the base
    /// is not a grey.
    /// </summary>
    public static IReadOnlyList<HarmonyColor> For(int r, int g, int b)
    {
        var color = ColorMath.ToLab(r, g, b);
        List<HarmonyColor> harmonies =
        [
            Shade("Shadow", color, -LightnessStep, CoolHue),
            Shade("Highlight", color, LightnessStep, WarmHue),
        ];
        if (color.Chroma >= GreyChroma)
            harmonies.AddRange([Turn("Complementary", 180), Turn("Triadic", 120), Turn("Triadic", 240)]);
        return harmonies;

        HarmonyColor Turn(string kind, double degrees)
        {
            var (tr, tg, tb) = PainterWheel.Turn(r, g, b, degrees);
            return new(kind, ColorMath.ToLab(tr, tg, tb), HexColor.Format(tr, tg, tb));
        }
    }

    /// <summary>Lighter or darker, with the hue moved a little toward the light's warm or cool side, as shading is painted.</summary>
    private static HarmonyColor Shade(string kind, Lab color, double step, double toward)
    {
        var target = color with { L = Math.Clamp(color.L + step, 0, 100) };
        if (color.Chroma >= GreyChroma)
        {
            var distance = (toward - color.Hue + 540) % 360 - 180; // the short way round, -180 to 180
            target = Lab.FromHue(target.L, color.Chroma, color.Hue + Math.Clamp(distance, -TemperatureStep, TemperatureStep));
        }
        return new(kind, target, ColorMath.ToHex(target));
    }
}
