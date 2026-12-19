using System.Globalization;

namespace Colorlyb.Core;

/// <summary>A color written as #RRGGBB, the way the paint charts and the catalog files give it.</summary>
public static class HexColor
{
    public static bool TryParse(string? hex, out int r, out int g, out int b)
    {
        (r, g, b) = (0, 0, 0);
        if (hex is not { Length: 7 } || hex[0] != '#')
            return false;

        return int.TryParse(hex.AsSpan(1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out r)
            & int.TryParse(hex.AsSpan(3, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out g)
            & int.TryParse(hex.AsSpan(5, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out b);
    }

    public static string Format(int r, int g, int b) => $"#{r:X2}{g:X2}{b:X2}";
}
