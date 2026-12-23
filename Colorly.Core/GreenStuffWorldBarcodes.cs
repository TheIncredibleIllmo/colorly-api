using System.Text.RegularExpressions;

namespace Colorly.Core;

/// <summary>
/// Green Stuff World's barcodes count up with the code, in two blocks: EAN-13 = the block's prefix + (the code minus the
/// block's start, as four digits) + the check digit. 1778 is 137 above 1641, so 8436574 5 0137 7. Each block was checked on
/// real barcodes at both ends and in between. Codes outside them return null: the first colorshifts (1552 to 1609) have
/// barcodes that do not follow the code, and Maxx Darth (11947) has a code of its own.
/// The catalog import stores the result as "derived", as it does with <see cref="VallejoBarcodes"/>.
/// </summary>
public static partial class GreenStuffWorldBarcodes
{
    public const string BrandName = "Green Stuff World";

    private static readonly (int First, int Last, string Prefix, int Start)[] Blocks =
    [
        (1656, 2639, "84365745", 1641),
        (2985, 4148, "84356465", 2640),
    ];

    /// <returns>The barcode as stored (EAN-13), or null when the code is in no checked block.</returns>
    public static string? FromCode(string? code)
    {
        if (code is null || CodePattern().Match(code.Trim()) is not { Success: true } match)
            return null;

        var number = int.Parse(match.Groups[1].Value);
        foreach (var (first, last, prefix, start) in Blocks)
        {
            if (number < first || number > last)
                continue;

            var digits = prefix + (number - start).ToString("D4");
            var sum = 0;
            for (var i = 0; i < digits.Length; i++)
                sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
            return digits + (10 - sum % 10) % 10;
        }

        return null;
    }

    [GeneratedRegex("^(?:GSW[ -]?)?([0-9]{4})$", RegexOptions.IgnoreCase)]
    private static partial Regex CodePattern();
}
