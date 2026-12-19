using System.Data;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Results;
using Dapper;

namespace Colorlyb.Api.Features.Explore;

public sealed record ListExploreBrandsQuery : IQuery;

public static class ListExploreBrandsHandler
{
    // Not in the server cache: the procedure takes about 2 ms at 3,000 paints, and browsers and CDNs already reuse the
    // response for a minute (ETag and Cache-Control). See docs/architecture/caching-strategy.md.
    public static async Task<Result<IReadOnlyList<ExploreBrandDto>>> Handle(
        ListExploreBrandsQuery query, IDbConnection db, CancellationToken ct) =>
        Result<IReadOnlyList<ExploreBrandDto>>.Success([.. await db.QueryAsync<ExploreBrandDto>(new CommandDefinition(
            "sp_ListExploreBrands", commandType: CommandType.StoredProcedure, cancellationToken: ct))]);
}

/// <summary>Anonymous: the catalog is the same for everyone.</summary>
public sealed class ListExploreBrandsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/explore/brands", async (IDbConnection db, CancellationToken ct) =>
                (await ListExploreBrandsHandler.Handle(new ListExploreBrandsQuery(), db, ct))
                .ToCacheableHttpResult(isPersonal: false))
            .WithName("ListExploreBrands")
            .WithTags("Explore")
            .WithSummary("Every brand with its paint and category counts: the first level of Explore")
            .Produces<IReadOnlyList<ExploreBrandDto>>();
}
