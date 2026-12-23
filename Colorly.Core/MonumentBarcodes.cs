using System.Text.RegularExpressions;

namespace Colorly.Core;

/// <summary>
/// The barcodes of Monument's first Pro Acryl paints, MPA-001 to MPA-075, follow the code: UPC-A = 628504411 + the last
/// two digits of the code + the check digit. MPA-001 gives 628504411018. It matches the eight bottles it was checked on
/// (001, 002, 005, 019, 045, 054, 064, 075). Every later range (Signature, 1-Step, AMP, primers, ...) has barcodes with
/// no relation to the code, so those come from the file only. The catalog import stores the result as "derived", as it
/// does with <see cref="VallejoBarcodes"/>.
/// </summary>
public static partial class MonumentBarcodes
{
    public const string BrandName = "Monument";
    private const string Prefix = "628504411";
    private const int LastCode = 75;

    /// <returns>The barcode as stored (EAN-13), or null when the code is not MPA-001 to MPA-075.</returns>
    public static string? FromCode(string? code)
    {
        if (code is null || CodePattern().Match(code.Trim()) is not { Success: true } match)
            return null;

        var number = match.Groups[1].Value;
        if (int.Parse(number) is < 1 or > LastCode)
            return null;

        var digits = "0" + Prefix + number;
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return digits + (10 - sum % 10) % 10;
    }

    [GeneratedRegex(@"^MPA-0([0-9]{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex CodePattern();
}
