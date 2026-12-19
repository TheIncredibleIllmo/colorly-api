using System.Text.RegularExpressions;

namespace Colorlyb.Core;

/// <summary>
/// Vallejo's retail barcodes follow its product code: EAN-13 = 8429551 (Vallejo's GS1 prefix) + the five digits of
/// the code without its dot + the check digit. 70.951 gives 8429551709514. The catalog import uses it to fill a
/// barcode the file leaves blank; the result is stored as "derived" until a bottle confirms it. It is a guess for any
/// bottle the formula was not checked on, so a real barcode in the file always wins.
/// </summary>
public static partial class VallejoBarcodes
{
    public const string BrandName = "Vallejo";
    private const string Prefix = "8429551";

    /// <returns>The EAN-13, or null when the code is not shaped like 70.951.</returns>
    public static string? FromCode(string? code)
    {
        if (code is null || !CodePattern().IsMatch(code.Trim()))
            return null;

        var digits = Prefix + code.Trim().Replace(".", "");
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return digits + (10 - sum % 10) % 10;
    }

    [GeneratedRegex(@"^\d{2}\.\d{3}$")]
    private static partial Regex CodePattern();
}
