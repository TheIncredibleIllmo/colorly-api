using System.ComponentModel;
using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Contracts;
using Colorly.Core;
using Dapper;

namespace Colorly.Api.Common.Colors;

/// <summary>A paint of the catalog that has a color, as sp_ListPaintColors returns it.</summary>
public sealed record CatalogColor
{
    public int Id { get; init; }
    public int BrandId { get; init; }
    public string Brand { get; init; } = "";
    public string? Category { get; init; }
    public string Name { get; init; } = "";
    public string HexCode { get; init; } = "";
    public bool IsDiscontinued { get; init; }
    public short RgbR { get; init; }
    public short RgbG { get; init; }
    public short RgbB { get; init; }
    public double L { get; init; }
    public double A { get; init; }
    public double B { get; init; }
}

/// <summary>
/// The paints closest to a color, for camera match, similar paints, harmonies, mixes and recipe conversion. The colors of the
/// whole catalog are one entry in the catalog cache and are compared here: a thousand comparisons take about a millisecond,
/// where the smallest Azure database needed most of a second for each color asked about.
/// </summary>
public sealed class CatalogColors(IDbConnection db, ICatalogCache cache)
{
    [ImmutableObject(true)] // never changed once read, so requests can share it
    private sealed record Catalog(IReadOnlyList<CatalogColor> Paints);

    private sealed record Marks
    {
        public int PaintId { get; init; }
        public bool IsFavorite { get; init; }
        public bool InExistences { get; init; }
    }

    /// <summary>Every paint of the catalog that has a color.</summary>
    public async Task<IReadOnlyList<CatalogColor>> AllAsync() =>
        (await cache.GetOrCreateAsync("paints:colors", async ct => new Catalog([.. await db.QueryAsync<CatalogColor>(
            new CommandDefinition("sp_ListPaintColors", commandType: CommandType.StoredProcedure, cancellationToken: ct))]),
            loaded => loaded.Paints.Count > 0)).Paints;

    /// <summary>
    /// For each target its closest paints (see <see cref="Nearest"/>), with the user's marks when there is a user. There is no
    /// distance cut-off: when nothing is close the nearest paints still come back, marked PoorMatch.
    /// </summary>
    public async Task<IReadOnlyList<IReadOnlyList<PaintMatchDto>>> NearestAsync(
        IReadOnlyList<Lab> targets, int take, CancellationToken ct,
        string? userId = null, bool ownedOnly = false, Func<CatalogColor, bool>? where = null)
    {
        IEnumerable<CatalogColor> paints = await AllAsync();
        if (where is not null)
            paints = paints.Where(where);

        Dictionary<int, Marks>? marks = null;
        if (ownedOnly)
        {
            marks = await MarksAsync(userId!, paintIds: null, ct);
            paints = paints.Where(paint => marks.TryGetValue(paint.Id, out var mark) && mark.InExistences);
        }

        List<CatalogColor> candidates = [.. paints];
        var nearest = targets.Select(target => Nearest(candidates, target, take)).ToList();
        if (userId is null)
            return nearest;

        marks ??= await MarksAsync(userId, nearest.SelectMany(matches => matches).Select(match => match.PaintId).Distinct(), ct);
        return [.. nearest.Select(matches => matches.Select(match =>
        {
            var mark = marks.GetValueOrDefault(match.PaintId);
            return match with { IsFavorite = mark?.IsFavorite ?? false, InExistences = mark?.InExistences ?? false };
        }).ToList())];
    }

    /// <summary>
    /// The closest paints to a color, nearest first, without one brand filling the list: every brand's closest paint is taken
    /// first, then every brand's second closest, and so on until there are enough. With one brand, those are simply its closest.
    /// </summary>
    public static IReadOnlyList<PaintMatchDto> Nearest(IEnumerable<CatalogColor> paints, Lab target, int take) =>
        [.. paints.Select(paint => (Paint: paint, DeltaE: ColorMath.DeltaE2000(target, new(paint.L, paint.A, paint.B))))
            .GroupBy(match => match.Paint.BrandId)
            .SelectMany(brand => brand.OrderBy(match => match.DeltaE).ThenBy(match => match.Paint.Id)
                .Select((match, turn) => (match.Paint, match.DeltaE, Turn: turn)))
            .OrderBy(match => match.Turn).ThenBy(match => match.DeltaE).ThenBy(match => match.Paint.Id)
            .Take(take)
            .OrderBy(match => match.DeltaE).ThenBy(match => match.Paint.Id)
            .Select(match => new PaintMatchDto
            {
                PaintId = match.Paint.Id,
                Brand = match.Paint.Brand,
                Category = match.Paint.Category,
                Name = match.Paint.Name,
                HexCode = match.Paint.HexCode,
                IsDiscontinued = match.Paint.IsDiscontinued,
                DeltaE = match.DeltaE,
                Confidence = match.DeltaE >= 10 ? 0 : (int)Math.Round(100 - match.DeltaE * 10, MidpointRounding.AwayFromZero),
                MatchQuality = match.DeltaE switch // enum keys, never display text (see localization-strategy.md)
                {
                    <= 1 => "Imperceptible",
                    <= 2 => "ExcellentMatch",
                    <= 5 => "GoodMatch",
                    _ => "PoorMatch"
                }
            })];

    private async Task<Dictionary<int, Marks>> MarksAsync(string userId, IEnumerable<int>? paintIds, CancellationToken ct) =>
        (await db.QueryAsync<Marks>(new CommandDefinition(
            "sp_GetPaintFlags", new { UserId = userId, PaintIds = paintIds is null ? null : string.Join(',', paintIds) },
            commandType: CommandType.StoredProcedure, cancellationToken: ct)))
        .ToDictionary(mark => mark.PaintId);
}
