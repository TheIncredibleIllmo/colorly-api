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
        app.MapGet("/explore/brands", async (IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<IReadOnlyList<ExploreBrandDto>>>(new ListExploreBrandsQuery(), ct))
                .ToCacheableHttpResult(isPersonal: false))
            .WithName("ListExploreBrands")
            .WithTags("Explore")
            .WithSummary("Every brand with its paint and category counts: the first level of Explore")
            .Produces<IReadOnlyList<ExploreBrandDto>>();
}
