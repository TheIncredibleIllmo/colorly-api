using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Common.Filters;

/// <summary>The color families a paint is sorted into (the computed Paints.ColorFamily column, see V8).</summary>
public static class ColorFamilies
{
    /// <summary>The colorFamily filter's value for paints with no color at all (a varnish, a medium, a thinner): they belong to no family.</summary>
    public const string None = "None";

    public static readonly IReadOnlyList<string> All =
        ["Red", "Orange", "Yellow", "Green", "Blue", "Purple", "Pink", "Brown", "White", "Grey", "Black"];

    /// <summary>Every value the colorFamily filter takes: the families, then None.</summary>
    public static readonly IReadOnlyList<string> Filters = [.. All, None];

    public static string? Find(string? name) =>
        Filters.FirstOrDefault(family => string.Equals(family, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>How a paint list is ordered. The value is what sp_ListPaints, sp_ListInventory and sp_ListFavoritePaints take as @Sort.</summary>
public static class PaintSorts
{
    public const string Default = "default";
    public const string Name = "name";
    public const string Code = "code";
    public const string Color = "color";
    public const string Newest = "newest";
    public const string Category = "category";

    /// <summary>The first bottle's barcode, and the brand's name: only the catalog list (Admin's sortable columns) orders by these two.</summary>
    public const string Barcode = "barcode";
    public const string Brand = "brand";

    public static readonly IReadOnlyList<string> All = [Default, Name, Code, Color, Newest, Barcode, Brand, Category];

    public static byte ToCode(string? sort) => (byte)Math.Max(0, All.ToList().FindIndex(s => string.Equals(s, sort?.Trim(), StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// The filters and paging that Explore, Existences and Favorites share. Blank text means "no filter".
/// Text filters ignore case; q matches part of a name or brand code.
/// </summary>
public abstract record PaintFilter : IQuery
{
    public string? Q { get; init; }
    public string? Category { get; init; }
    public string? Finish { get; init; }
    public string? ColorFamily { get; init; }

    /// <summary>true: only discontinued paints; false: only paints still sold; null: both.</summary>
    public bool? Discontinued { get; init; }
    public string? Sort { get; init; }
    public int Skip { get; init; }
    public int Take { get; init; } = 20;

    protected static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The same filters written one way, for the cache key.</summary>
    protected string FilterKey() => string.Join('&',
        $"q={Clean(Q)?.ToLowerInvariant()}", $"c={Clean(Category)?.ToLowerInvariant()}", $"f={Clean(Finish)?.ToLowerInvariant()}",
        $"cf={ColorFamilies.Find(ColorFamily)?.ToLowerInvariant()}", $"d={Discontinued}", $"s={PaintSorts.ToCode(Sort)}",
        $"skip={Skip}", $"take={Take}");

    /// <summary>
    /// Settles what <see cref="Q"/> means for this request. With a search engine that finds paints, those paints (best match
    /// first) go to the procedure and SQL applies every other filter; the plain LIKE stays off. When there is no engine, it is
    /// down or it finds nothing (a word inside a name, such as "belcher" in Leadbelcher, is not a prefix), the procedure
    /// keeps the LIKE it always had.
    /// </summary>
    protected async Task ApplyTextSearchAsync(DynamicParameters parameters, IPaintSearch search, int? brandId, string? brand, CancellationToken ct)
    {
        parameters.Add("UseMatches", false);
        var text = Clean(Q);
        if (text is null)
            return;

        var ids = await search.FindAsync(new PaintSearchRequest(text, brandId, Clean(brand), Clean(Category)), ct);
        if (ids is not { Count: > 0 })
            return;

        var matches = new DataTable();
        matches.Columns.Add("PaintId", typeof(int));
        matches.Columns.Add("Rank", typeof(int));
        for (var rank = 0; rank < ids.Count; rank++)
            matches.Rows.Add(ids[rank], rank);

        parameters.Add("Q", null);
        parameters.Add("UseMatches", true);
        parameters.Add("Matches", matches.AsTableValuedParameter("dbo.PaintMatchTableType"));
    }

    public DynamicParameters ToParameters()
    {
        var parameters = new DynamicParameters();
        parameters.Add("Q", Clean(Q));
        parameters.Add("Category", Clean(Category));
        parameters.Add("Finish", Clean(Finish));
        parameters.Add("ColorFamily", ColorFamilies.Find(ColorFamily));
        parameters.Add("Discontinued", Discontinued);
        parameters.Add("Sort", PaintSorts.ToCode(Sort));
        parameters.Add("Skip", Skip);
        parameters.Add("Take", Take);
        return parameters;
    }
}

public abstract class PaintFilterValidator<T> : AbstractValidator<T> where T : PaintFilter
{
    protected PaintFilterValidator()
    {
        RuleFor(query => query.Q).MaximumLength(64);
        RuleFor(query => query.Category).MaximumLength(64);
        RuleFor(query => query.Finish).MaximumLength(64);
        RuleFor(query => query.ColorFamily)
            .Must(family => string.IsNullOrWhiteSpace(family) || ColorFamilies.Find(family) is not null)
            .WithMessage($"Must be one of: {string.Join(", ", ColorFamilies.Filters)}.");
        RuleFor(query => query.Sort)
            .Must(sort => string.IsNullOrWhiteSpace(sort) || PaintSorts.All.Contains(sort.Trim(), StringComparer.OrdinalIgnoreCase))
            .WithMessage($"Must be one of: {string.Join(", ", PaintSorts.All)}.");
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}
