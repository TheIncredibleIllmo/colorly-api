using System.ComponentModel;
using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Filters;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

/// <summary>
/// The catalog list behind Explore. UserId is null for an anonymous caller. Owned and Favorite need a user, and they make
/// the result personal, so it is not cached.
/// </summary>
public sealed record SearchPaintsQuery : PaintFilter
{
    public string? Brand { get; init; }
    public int? BrandId { get; init; }
    public string? UserId { get; init; }
    public bool? Owned { get; init; }
    public bool? Favorite { get; init; }

    /// <summary>Turns the chosen Sort round (Admin's sortable columns).</summary>
    public bool Reverse { get; init; }

    public bool IsPersonal => Owned is not null || Favorite is not null;

    /// <summary>
    /// Only the pages a browsing user asks for again and again are kept: the same for everyone, no free text, and the
    /// app's own page size, aligned to it. Anything else is a few milliseconds from the database and would only add keys.
    /// </summary>
    public bool IsCacheable => !IsPersonal && string.IsNullOrWhiteSpace(Q) && Take == BrowsePageSize && Skip % BrowsePageSize == 0;

    public const int BrowsePageSize = 20;

    public string CacheKey => $"paints:list:b={BrandId}&bn={Clean(Brand)?.ToLowerInvariant()}&r={Reverse}&{FilterKey()}";

    public async Task<DynamicParameters> ToParametersAsync(bool withUser, IPaintSearch search, CancellationToken ct)
    {
        var parameters = ToParameters();
        await ApplyTextSearchAsync(parameters, search, BrandId, Brand, ct);
        parameters.Add("Brand", Clean(Brand));
        parameters.Add("BrandId", BrandId);
        parameters.Add("Reverse", Reverse);
        if (withUser)
        {
            parameters.Add("UserId", UserId);
            parameters.Add("Owned", Owned);
            parameters.Add("Favorite", Favorite);
        }
        return parameters;
    }
}

/// <summary>One page of paints. Immutable once built, so the cache can share it between requests.</summary>
[ImmutableObject(true)]
public sealed record PaintListPage(IReadOnlyList<PaintListItemDto> Items, int Total);

public sealed class SearchPaintsValidator : PaintFilterValidator<SearchPaintsQuery>
{
    public SearchPaintsValidator()
    {
        RuleFor(query => query.Brand).MaximumLength(200);
        RuleFor(query => query.BrandId).GreaterThan(0);
    }
}

public static class SearchPaintsHandler
{
    private sealed record UserFlags
    {
        public int PaintId { get; init; }
        public bool IsFavorite { get; init; }
        public bool InExistences { get; init; }
    }

    public static async Task<Result<PaintListPage>> Handle(SearchPaintsQuery query, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct)
    {
        // A page that depends on the user's own lists is read fresh.
        if (query.IsPersonal)
            return Result<PaintListPage>.Success(await LoadAsync(db, search, query, withUser: true, ct));

        // Everyone gets the same page, so a browse page is cached once (and only when it has paints, so a made-up
        // category cannot add keys); the signed-in caller's marks are added on top.
        var page = query.IsCacheable
            ? await cache.GetOrCreateAsync(query.CacheKey, async innerCt => await LoadAsync(db, search, query, withUser: false, innerCt),
                loaded => loaded.Items.Count > 0, ct)
            : await LoadAsync(db, search, query, withUser: false, ct);
        if (query.UserId is null)
            return Result<PaintListPage>.Success(page);

        var marked = await MarkAsync(db, query.UserId, page.Items, ct);
        return Result<PaintListPage>.Success(page with { Items = marked });
    }

    private static async Task<PaintListPage> LoadAsync(
        IDbConnection db, IPaintSearch search, SearchPaintsQuery query, bool withUser, CancellationToken ct)
    {
        var parameters = await query.ToParametersAsync(withUser, search, ct);
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListPaints", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<PaintListItemDto>()).ToList();
        var total = await results.ReadSingleAsync<int>();
        return new PaintListPage(items, total);
    }

    private static async Task<IReadOnlyList<PaintListItemDto>> MarkAsync(
        IDbConnection db, string userId, IReadOnlyList<PaintListItemDto> items, CancellationToken ct)
    {
        if (items.Count == 0)
            return items;

        var flags = (await db.QueryAsync<UserFlags>(new CommandDefinition(
                "sp_GetPaintFlags", new { UserId = userId, PaintIds = string.Join(',', items.Select(item => item.Id)) },
                commandType: CommandType.StoredProcedure, cancellationToken: ct)))
            .ToDictionary(flag => flag.PaintId);

        return [.. items.Select(item => item with
        {
            IsFavorite = flags.TryGetValue(item.Id, out var flag) && flag.IsFavorite,
            InExistences = flag is { InExistences: true }
        })];
    }
}

public sealed class SearchPaintsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints", async Task<IResult> (
                ClaimsPrincipal user, IValidator<SearchPaintsQuery> validator, IDbConnection db, ICatalogCache cache, IPaintSearch search,
                CancellationToken ct,
                string? brand = null, int? brandId = null, string? category = null, string? q = null, string? finish = null,
                string? colorFamily = null, bool? discontinued = null, bool? owned = null, bool? favorite = null,
                string? sort = null, bool reverse = false, int skip = 0, int take = 20) =>
            {
                var signedIn = user.IsSignedInUser();
                if (!signedIn && (owned is not null || favorite is not null))
                    return TypedResults.Unauthorized(); // "my paints" needs to know who

                var query = new SearchPaintsQuery
                {
                    Brand = brand,
                    BrandId = brandId,
                    Category = category,
                    Q = q,
                    Finish = finish,
                    ColorFamily = colorFamily,
                    Discontinued = discontinued,
                    Sort = sort,
                    Reverse = reverse,
                    Skip = skip,
                    Take = take,
                    UserId = signedIn ? user.UserId() : null,
                    Owned = owned,
                    Favorite = favorite
                };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await SearchPaintsHandler.Handle(query, db, cache, search, ct)).ToCacheableHttpResult(isPersonal: signedIn);
            })
            .WithName("SearchPaints")
            .WithTags("Paints")
            .WithSummary("Explore the catalog: paints filtered by brand, category, text, finish, color family and more")
            .Produces<PaintListPage>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
}
