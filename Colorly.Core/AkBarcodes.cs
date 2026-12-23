using System.Text.RegularExpressions;

namespace Colorly.Core;

/// <summary>
/// The barcodes of AK's 3rd Generation paints count up with the code, block by block: EAN-13 = 8435568 + (the last three
/// digits of the code + the block's offset) + the check digit. AK11233 gives 233 + 30233 = 30466, so 8435568304666. Each
/// block was checked on real barcodes near both of its ends. Codes outside a block return null: AK11376 to AK11380 sit
/// where the AFV offset changes, and the products released later (coloured primers, effects, Color Punch) are unchecked.
/// The catalog import stores the result as "derived", as it does with <see cref="VallejoBarcodes"/>.
/// </summary>
public static partial class AkBarcodes
{
    public const string BrandName = "AK";
    private const string Prefix = "8435568";

    private static readonly (int First, int Last, int Offset)[] Blocks =
    [
        (1, 236, 30233),   // general range, inks and mediums
        (237, 242, 30447), // varnishes; white, grey and black primers
        (301, 375, 30663), // AFV
        (381, 387, 30756), // AFV, released later
        (401, 440, 30666), // Figures
        (801, 920, 30664), // Air
    ];

    /// <returns>The barcode as stored (EAN-13), or null when the code is in no checked block.</returns>
    public static string? FromCode(string? code)
    {
        if (code is null || CodePattern().Match(code.Trim()) is not { Success: true } match)
            return null;

        var number = int.Parse(match.Groups[1].Value);
        foreach (var (first, last, offset) in Blocks)
        {
            if (number < first || number > last)
                continue;

            var digits = Prefix + (number + offset);
            var sum = 0;
            for (var i = 0; i < digits.Length; i++)
                sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
            return digits + (10 - sum % 10) % 10;
        }

        return null;
    }

    [GeneratedRegex(@"^AK[ -]?11([0-9]{3})$", RegexOptions.IgnoreCase)]
    private static partial Regex CodePattern();
}
