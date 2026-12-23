namespace Colorly.Core;

/// <summary>The colors a painter puts next to a base color. Each is a target; the catalog then gives the closest paints.</summary>
public static class ColorHarmony
{
    /// <summary>Below this strength a color is a grey: it has no hue to turn, so it has no opposite.</summary>
    private const double GreyChroma = 8;

    private const double LightnessStep = 15, TemperatureStep = 10;
    private const double WarmHue = 90, CoolHue = 280;

    /// <summary>Shadow and highlight always; complementary and the two triadic colors when the base is not a grey.</summary>
    public static IReadOnlyList<(string Kind, Lab Target)> For(Lab color)
    {
        List<(string, Lab)> harmonies =
        [
            ("Shadow", Shade(color, -LightnessStep, CoolHue)),
            ("Highlight", Shade(color, LightnessStep, WarmHue)),
        ];
        if (color.Chroma >= GreyChroma)
            harmonies.AddRange([("Complementary", Turn(color, 180)), ("Triadic", Turn(color, 120)), ("Triadic", Turn(color, 240))]);
        return harmonies;
    }

    private static Lab Turn(Lab color, double degrees) => Lab.FromHue(color.L, color.Chroma, color.Hue + degrees);

    /// <summary>Lighter or darker, with the hue moved a little toward the light's warm or cool side, as shading is painted.</summary>
    private static Lab Shade(Lab color, double step, double toward)
    {
        var lightness = Math.Clamp(color.L + step, 0, 100);
        if (color.Chroma < GreyChroma)
            return color with { L = lightness };

        var distance = (toward - color.Hue + 540) % 360 - 180; // the short way round, -180 to 180
        return Lab.FromHue(lightness, color.Chroma, color.Hue + Math.Clamp(distance, -TemperatureStep, TemperatureStep));
    }
}
