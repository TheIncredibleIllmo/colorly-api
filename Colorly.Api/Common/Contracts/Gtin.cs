namespace Colorly.Api.Common.Contracts;

/// <summary>Retail barcodes, stored as EAN-13 or EAN-8. See docs/architecture/existences.md.</summary>
public static class Gtin
{
    /// <returns>The stored form, or null when the code is not valid.</returns>
    public static string? Normalize(string code)
    {
        if (!code.All(char.IsAsciiDigit))
            return null;

        return code.Length switch
        {
            13 when HasValidCheckDigit(code) => code,
            12 when HasValidCheckDigit(code) => "0" + code, // UPC-A
            8 when HasValidCheckDigit(code) => code,        // EAN-8
            8 => ExpandUpcE(code),
            _ => null
        };
    }

    private static string? ExpandUpcE(string code)
    {
        if (code[0] is not ('0' or '1'))
            return null;

        var digits = code.Substring(1, 6);
        var body = digits[5] switch
        {
            '0' or '1' or '2' => $"{digits[..2]}{digits[5]}0000{digits[2..5]}",
            '3' => $"{digits[..3]}00000{digits[3..5]}",
            '4' => $"{digits[..4]}00000{digits[4]}",
            _ => $"{digits[..5]}0000{digits[5]}"
        };
        var upcA = $"{code[0]}{body}{code[7]}";
        return HasValidCheckDigit(upcA) ? "0" + upcA : null;
    }

    // From the right, excluding the check digit, the weights alternate 3, 1, 3, ...
    private static bool HasValidCheckDigit(string code)
    {
        var sum = 0;
        for (var i = code.Length - 2; i >= 0; i--)
            sum += (code[i] - '0') * ((code.Length - 2 - i) % 2 == 0 ? 3 : 1);
        return (10 - sum % 10) % 10 == code[^1] - '0';
    }
}
