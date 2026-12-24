using System.Text.RegularExpressions;

namespace Colorly.Core;

/// <summary>
/// AMMO's barcodes hold the product code: EAN-13 = 8432074 + five digits + the check digit. For ATOM they are the code's own
/// (ATOM-20061 gives 8432074 20061 1); for Ionic they are a 9 and the code's four (IONIC-0100 gives 8432074 90100 6). Checked
/// on real barcodes at both ends of Ionic and across ATOM. Only single paints: sets and other codes return null.
/// The catalog import stores the result as "derived", as it does with <see cref="VallejoBarcodes"/>.
/// </summary>
public static partial class AmmoBarcodes
{
    public const string BrandName = "AMMO by Mig Jimenez";
    private const string Prefix = "8432074";
    private const int LastIonic = 180;

    /// <returns>The barcode as stored (EAN-13), or null when the code is not a single ATOM or Ionic paint.</returns>
    public static string? FromCode(string? code)
    {
        if (code is null || CodePattern().Match(code.Trim()) is not { Success: true } match)
            return null;

        var ionic = match.Groups["ionic"];
        if (ionic.Success && int.Parse(ionic.Value) is 0 or > LastIonic)
            return null;

        var digits = Prefix + (ionic.Success ? "9" + ionic.Value : match.Groups["atom"].Value);
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return digits + (10 - sum % 10) % 10;
    }

    // ATOM paints are 20000 to 20199 and the thinner 20500; 206xx and up are sets.
    [GeneratedRegex("^(?:ATOM[ -]?(?<atom>20[01][0-9]{2}|20500)|IONIC[ -]?(?<ionic>0[0-9]{3}))$", RegexOptions.IgnoreCase)]
    private static partial Regex CodePattern();
}
