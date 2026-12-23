namespace Colorly.Core;

/// <summary>A paint's color and how many parts of it go in the mix.</summary>
public readonly record struct MixPart(int R, int G, int B, double Parts);

/// <summary>
/// Predicts the color of mixed paint with Kubelka-Munk: pigments absorb light, so blue and yellow give green, not the grey
/// an average of the two colors gives. It works from the three screen channels instead of a measured spectrum, so the result
/// is a guide to try on a palette, not a promise.
/// </summary>
public static class PaintMixer
{
    /// <summary>The lowest and highest reflectance used: no real paint absorbs or reflects all light, and 0 would divide by zero.</summary>
    private const double MinReflectance = 0.005, MaxReflectance = 0.995;

    /// <summary>
    /// A pale paint is full of white pigment, which scatters light and covers a dark one more than its share of the pot says.
    /// Each part counts by its luminance, and never less than this, so that black still darkens a mix.
    /// </summary>
    private const double MinStrength = 0.02;

    public static (int R, int G, int B) Mix(ReadOnlySpan<MixPart> parts)
    {
        double red = 0, green = 0, blue = 0, total = 0;
        foreach (var part in parts)
        {
            var (r, g, b) = (ColorMath.ToLinear(part.R), ColorMath.ToLinear(part.G), ColorMath.ToLinear(part.B));
            var weight = part.Parts * Math.Max(MinStrength, 0.2126 * r + 0.7152 * g + 0.0722 * b);
            red += weight * Absorption(r);
            green += weight * Absorption(g);
            blue += weight * Absorption(b);
            total += weight;
        }

        if (total <= 0)
            throw new ArgumentException("A mix needs at least one part.", nameof(parts));

        // One paint alone keeps its exact color; the reflectance limits would shift pure black or white a little.
        return parts.Length == 1
            ? (parts[0].R, parts[0].G, parts[0].B)
            : (Channel(red / total), Channel(green / total), Channel(blue / total));
    }

    /// <summary>Kubelka-Munk K/S: how much a layer absorbs for each unit it scatters.</summary>
    private static double Absorption(double reflectance)
    {
        var r = Math.Clamp(reflectance, MinReflectance, MaxReflectance);
        return (1 - r) * (1 - r) / (2 * r);
    }

    private static int Channel(double absorption) =>
        ColorMath.ToChannel(1 + absorption - Math.Sqrt(absorption * absorption + 2 * absorption));
}
