using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Explore;

public sealed record ListExploreBrandsQuery : IQuery;

public static class ListExploreBrandsHandler
{
    public static async Task<Result<IReadOnlyList<ExploreBrandDto>>> Handle(
        ListExploreBrandsQuery query, IDbConnection db, ICatalogCache cache, CancellationToken ct) =>
        Result<IReadOnlyList<ExploreBrandDto>>.Success(await BrandsAsync(db, cache, ct));

    /// <summary>All brands, from the cache when it has them. The brand page checks its id against this list.</summary>
    internal static ValueTask<ExploreBrandDto[]> BrandsAsync(IDbConnection db, ICatalogCache cache, CancellationToken ct) =>
        cache.GetOrCreateAsync("explore:brands", async innerCt =>
            (await db.QueryAsync<ExploreBrandDto>(new CommandDefinition(
                "sp_ListExploreBrands", commandType: CommandType.StoredProcedure, cancellationToken: innerCt))).ToArray(), ct);
}

/// <summary>Anonymous: the catalog is the same for everyone.</summary>
public sealed class ListExploreBrandsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/explore/brands", async (IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<IReadOnlyList<ExploreBrandDto>>>(new ListExploreBrandsQuery(), ct))
                .ToCacheableHttpResult(isPersonal: false))
            .WithName("ListExploreBrands")
            .WithTags("Explore")
            .WithSummary("Every brand with its paint and category counts: the first level of Explore")
            .Produces<IReadOnlyList<ExploreBrandDto>>();
}
