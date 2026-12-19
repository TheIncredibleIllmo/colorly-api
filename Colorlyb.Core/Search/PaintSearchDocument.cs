using System.Text.Json.Serialization;

namespace Colorlyb.Core.Search;

/// <summary>One paint as the index holds it. Only text people type is searched; colors, finish and the rest stay in SQL.</summary>
public sealed record PaintSearchDocument
{
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("brandId")] public int BrandId { get; init; }
    [JsonPropertyName("brand")] public string Brand { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("nameEs")] public string? NameEs { get; init; }
    [JsonPropertyName("brandCode")] public string? BrandCode { get; init; }

    /// <summary>The code without dots, dashes and spaces, so "70951" finds 70.951.</summary>
    [JsonPropertyName("codeNormalized")] public string? CodeNormalized { get; init; }

    /// <summary>The codes printed on the bottles (as printed, and without separators).</summary>
    [JsonPropertyName("packageCodes")] public IReadOnlyList<string> PackageCodes { get; init; } = [];

    [JsonPropertyName("category")] public string? Category { get; init; }

    /// <summary>The row sp_ListPaintSearchDocuments returns.</summary>
    internal sealed record Row(
        int Id, int BrandId, string Brand, string Name, string? NameEs, string? BrandCode, string? BrandCodeNormalized,
        string? Category, string? PackageCodes)
    {
        public PaintSearchDocument ToDocument() => new()
        {
            Id = Id,
            BrandId = BrandId,
            Brand = Brand,
            Name = Name,
            NameEs = NameEs,
            BrandCode = BrandCode,
            CodeNormalized = BrandCodeNormalized,
            Category = Category,
            PackageCodes = [.. PackageCodeList(PackageCodes)]
        };

        private static IEnumerable<string> PackageCodeList(string? joined)
        {
            foreach (var code in (joined ?? "").Split('\u001f', StringSplitOptions.RemoveEmptyEntries))
            {
                yield return code;
                if (BrandCodes.Normalize(code) is { } normalized && normalized != code)
                    yield return normalized;
            }
        }
    }
}
