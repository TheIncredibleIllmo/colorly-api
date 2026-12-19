namespace Colorly.Core;

/// <summary>
/// A brand's product code as the database matches it: Paints.BrandCodeNormalized is the code in upper case without
/// spaces, dots or dashes. See docs/architecture/existences.md.
/// </summary>
public static class BrandCodes
{
    public const int MaxLength = 32;
    private const int MinCandidateLength = 3;
    private const int MaxCandidates = 300; // a pot photo also reads the importer's sticker and a price tag: a small cap dropped the code

    /// <summary>The stored form, or null when nothing is left to match (blank, or only separators).</summary>
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return null;

        var normalized = code.Replace(" ", "").Replace(".", "").Replace("-", "").ToUpperInvariant();
        return normalized.Length is > 0 and <= MaxLength && normalized.Any(char.IsLetterOrDigit) ? normalized : null;
    }

    /// <summary>
    /// What OCR text could mean as a code: every word and every pair of adjacent words, normalized, without the
    /// punctuation around a word. There are no per-brand rules; text that is not a code matches no paint.
    /// </summary>
    public static IReadOnlyList<string> Candidates(IEnumerable<string> lines)
    {
        var tokens = new List<string>();
        foreach (var line in lines)
        {
            var words = line
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(TrimEdges)
                .Where(word => word.Length > 0)
                .ToList();

            tokens.AddRange(words);
            for (var i = 0; i + 1 < words.Count; i++)
                tokens.Add(words[i] + words[i + 1]);
        }

        return tokens
            .Select(Normalize)
            .OfType<string>()
            .Where(token => token.Length >= MinCandidateLength)
            .Distinct()
            .Take(MaxCandidates)
            .ToList();
    }

    // Punctuation at either end of a word ("70.951," or "(AK11001)"); dots and dashes inside it stay.
    private static string TrimEdges(string word)
    {
        var start = 0;
        var end = word.Length;
        while (start < end && !char.IsLetterOrDigit(word[start])) start++;
        while (end > start && !char.IsLetterOrDigit(word[end - 1])) end--;
        return word[start..end];
    }
}
