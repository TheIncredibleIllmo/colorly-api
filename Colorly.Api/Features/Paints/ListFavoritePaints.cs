using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Filters;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

public sealed record PaginatedPaints(IReadOnlyList<PaintListItemDto> Items, int Total);

/// <summary>Your favorites with the filters Explore has, plus Owned (true: only paints in your Existences, false: only the others).</summary>
public sealed record ListFavoritePaintsQuery : PaintFilter
{
    public required string UserId { get; init; }
    public int? BrandId { get; init; }
    public bool? Owned { get; init; }

    public async Task<DynamicParameters> ToParametersAsync(IPaintSearch search, CancellationToken ct)
    {
        var parameters = ToParameters();
        await ApplyTextSearchAsync(parameters, search, BrandId, null, ct);
        parameters.Add("UserId", UserId);
        parameters.Add("BrandId", BrandId);
        parameters.Add("Owned", Owned);
        return parameters;
    }
}

public sealed class ListFavoritePaintsValidator : PaintFilterValidator<ListFavoritePaintsQuery>
{
    public ListFavoritePaintsValidator() => RuleFor(query => query.BrandId).GreaterThan(0);
}

public static class ListFavoritePaintsHandler
{
    public static async Task<Result<PaginatedPaints>> Handle(ListFavoritePaintsQuery query, IDbConnection db, IPaintSearch search, CancellationToken ct)
    {
        var parameters = await query.ToParametersAsync(search, ct);
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListFavoritePaints", parameters,
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<PaintListItemDto>()).ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedPaints>.Success(new(items, total));
    }
}

public sealed class ListFavoritePaintsEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/users/me/favorite-paints", async (
                ClaimsPrincipal user, IValidator<ListFavoritePaintsQuery> validator, IDbConnection db, IPaintSearch search, CancellationToken ct,
                int? brandId = null, string? category = null, string? q = null, string? finish = null, string? colorFamily = null,
                bool? discontinued = null, bool? owned = null, string? sort = null, int skip = 0, int take = 20) =>
            {
                var query = new ListFavoritePaintsQuery
                {
                    UserId = user.UserId(),
                    BrandId = brandId,
                    Category = category,
                    Q = q,
                    Finish = finish,
                    ColorFamily = colorFamily,
                    Discontinued = discontinued,
                    Owned = owned,
                    Sort = sort,
                    Skip = skip,
                    Take = take
                };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListFavoritePaintsHandler.Handle(query, db, search, ct)).ToHttpResult();
            })
            .WithName("ListFavoritePaints")
            .WithTags("Favorites")
            .WithSummary("Your favorite paints, filtered like Explore; most recently saved first unless sorted")
            .Produces<PaginatedPaints>()
            .ProducesValidationProblem();
}
