namespace Colorly.Core;

/// <summary>A color in CIELAB (D65): lightness, and two axes that hold hue and strength.</summary>
public readonly record struct Lab(double L, double A, double B)
{
    /// <summary>How strong the color is; near 0 is a grey.</summary>
    public double Chroma => Math.Sqrt(A * A + B * B);

    /// <summary>Hue in degrees, 0 to 360: about 40 red, 90 yellow, 140 green, 280 blue.</summary>
    public double Hue => (Math.Atan2(B, A) * 180 / Math.PI + 360) % 360;

    public static Lab FromHue(double l, double chroma, double hue)
    {
        var radians = hue * Math.PI / 180;
        return new(l, chroma * Math.Cos(radians), chroma * Math.Sin(radians));
    }
}

/// <summary>
/// The color formulas: sRGB to CIELAB (fn_RGBtoLAB does the same in SQL when a paint is stored; tests hold both to the same
/// published values) and the CIEDE2000 difference, which only exists here.
/// </summary>
public static class ColorMath
{
    private const double WhiteX = 0.95047, WhiteZ = 1.08883;
    private static readonly double Pow25To7 = Math.Pow(25, 7);

    /// <summary>An sRGB channel (0 to 255) as the share of light it reflects (0 to 1).</summary>
    public static double ToLinear(int channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    /// <summary>Back to an sRGB channel; a value a screen cannot show is cut to the nearest one it can.</summary>
    public static int ToChannel(double linear)
    {
        var value = linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        return (int)Math.Round(Math.Clamp(value, 0, 1) * 255);
    }

    public static Lab ToLab(int r, int g, int b)
    {
        var (lr, lg, lb) = (ToLinear(r), ToLinear(g), ToLinear(b));
        var x = Curve((0.4124564 * lr + 0.3575761 * lg + 0.1804375 * lb) / WhiteX);
        var y = Curve(0.2126729 * lr + 0.7151522 * lg + 0.0721750 * lb);
        var z = Curve((0.0193339 * lr + 0.1191920 * lg + 0.9503041 * lb) / WhiteZ);
        return new(116 * y - 16, 500 * (x - y), 200 * (y - z));

        static double Curve(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116;
    }

    /// <summary>The nearest color a screen can show, as #RRGGBB.</summary>
    public static string ToHex(Lab lab)
    {
        var fy = (lab.L + 16) / 116;
        var x = Inverse(fy + lab.A / 500) * WhiteX;
        var y = Inverse(fy);
        var z = Inverse(fy - lab.B / 200) * WhiteZ;
        return HexColor.Format(
            ToChannel(3.2404542 * x - 1.5371385 * y - 0.4985314 * z),
            ToChannel(-0.9692660 * x + 1.8760108 * y + 0.0415560 * z),
            ToChannel(0.0556434 * x - 0.2040259 * y + 1.0572252 * z));

        static double Inverse(double t) => t * t * t > 0.008856 ? t * t * t : (t - 16.0 / 116) / 7.787;
    }

    /// <summary>CIEDE2000: how different two colors look. About 1 is the smallest difference an eye sees.</summary>
    public static double DeltaE2000(Lab one, Lab two)
    {
        var meanChroma7 = Math.Pow((one.Chroma + two.Chroma) / 2, 7);
        var g = 0.5 * (1 - Math.Sqrt(meanChroma7 / (meanChroma7 + Pow25To7)));
        var first = one with { A = (1 + g) * one.A };
        var second = two with { A = (1 + g) * two.A };
        var (c1, c2, h1, h2) = (first.Chroma, second.Chroma, first.Hue, second.Hue);
        var grey = c1 * c2 == 0;

        var dh = grey ? 0 : h2 - h1;
        if (dh > 180) dh -= 360;
        else if (dh < -180) dh += 360;

        var meanL = (one.L + two.L) / 2;
        var meanC = (c1 + c2) / 2;
        var meanH = h1 + h2;
        if (!grey)
            meanH = Math.Abs(h1 - h2) <= 180 ? meanH / 2 : meanH < 360 ? (meanH + 360) / 2 : (meanH - 360) / 2;

        var t = 1 - 0.17 * Cos(meanH - 30) + 0.24 * Cos(2 * meanH) + 0.32 * Cos(3 * meanH + 6) - 0.20 * Cos(4 * meanH - 63);
        var theta = 30 * Math.Exp(-Math.Pow((meanH - 275) / 25, 2));
        var meanC7 = Math.Pow(meanC, 7);
        var lightness50 = Math.Pow(meanL - 50, 2);

        var l = (two.L - one.L) / (1 + 0.015 * lightness50 / Math.Sqrt(20 + lightness50));
        var c = (c2 - c1) / (1 + 0.045 * meanC);
        var h = 2 * Math.Sqrt(c1 * c2) * Sin(dh / 2) / (1 + 0.015 * meanC * t);
        var rotation = -Sin(2 * theta) * 2 * Math.Sqrt(meanC7 / (meanC7 + Pow25To7));

        return Math.Sqrt(l * l + c * c + h * h + rotation * c * h);

        static double Cos(double degrees) => Math.Cos(degrees * Math.PI / 180);
        static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);
    }
}
