namespace Colorly.Core;

/// <summary>
/// The painter's color wheel: red, yellow and blue a third of a turn apart, so red faces green, blue faces orange and yellow
/// faces purple, as painters learn it. A screen's own wheel puts cyan opposite red. The web app draws the same wheel with the
/// same table (src/features/color-wheel/lib/painterWheel.ts in colorly-web); tests on both sides hold the same values.
/// </summary>
public static class PainterWheel
{
    private const double Step = 15;

    // The screen hue (HSV) at every 15 degrees of the painter's wheel. Between two entries it is a straight line.
    private static readonly double[] ScreenHues =
        [0, 8, 17, 26, 34, 41, 48, 54, 60, 81, 103, 123, 138, 155, 171, 187, 204, 219, 234, 251, 267, 282, 298, 329, 360];

    /// <summary>Where a screen hue sits on the painter's wheel, in degrees.</summary>
    public static double FromScreenHue(double hue)
    {
        hue = Wrap(hue);
        var i = 1;
        while (ScreenHues[i] < hue) i++;
        return (i - 1 + (hue - ScreenHues[i - 1]) / (ScreenHues[i] - ScreenHues[i - 1])) * Step;
    }

    /// <summary>The screen hue at an angle of the painter's wheel.</summary>
    public static double ToScreenHue(double angle)
    {
        var position = Wrap(angle) / Step;
        var i = (int)position;
        return ScreenHues[i] + (ScreenHues[i + 1] - ScreenHues[i]) * (position - i);
    }

    /// <summary>The color that many degrees round the wheel, just as strong and as bright.</summary>
    public static (int R, int G, int B) Turn(int r, int g, int b, double degrees)
    {
        var (hue, saturation, value) = ToHsv(r, g, b);
        return FromHsv(ToScreenHue(FromScreenHue(hue) + degrees), saturation, value);
    }

    private static double Wrap(double degrees) => (degrees % 360 + 360) % 360;

    private static (double Hue, double Saturation, double Value) ToHsv(int r, int g, int b)
    {
        double max = Math.Max(r, Math.Max(g, b)), range = max - Math.Min(r, Math.Min(g, b));
        var hue = range == 0 ? 0
            : max == r ? (g - b) / range
            : max == g ? (b - r) / range + 2
            : (r - g) / range + 4;
        return (Wrap(hue * 60), max == 0 ? 0 : range / max, max / 255);
    }

    private static (int R, int G, int B) FromHsv(double hue, double saturation, double value)
    {
        return (Channel(5), Channel(3), Channel(1));

        int Channel(int offset)
        {
            var k = (offset + hue / 60) % 6;
            return (int)Math.Round((value - value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)) * 255, MidpointRounding.AwayFromZero);
        }
    }
}
