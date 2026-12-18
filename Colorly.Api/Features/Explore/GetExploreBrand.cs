using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Explore;

public sealed record GetExploreBrandQuery(int BrandId) : IQuery;

public static class GetExploreBrandHandler
{
    private sealed record CategoryRow
    {
        public string Name { get; init; } = "";
        public int PaintCount { get; init; }
        public string? SampleHexCodes { get; init; }
    }

    public static async Task<Result<ExploreBrandPageDto>> Handle(
        GetExploreBrandQuery query, IDbConnection db, ICatalogCache cache, CancellationToken ct)
    {
        // Checked against the cached brand list, so a wrong id is never cached and never reaches the database.
        var brand = (await ListExploreBrandsHandler.BrandsAsync(db, cache, ct)).FirstOrDefault(b => b.Id == query.BrandId);
        if (brand is null)
            return Result<ExploreBrandPageDto>.Failure(Error.NotFound("Brand.NotFound", "The brand does not exist."));

        var categories = await cache.GetOrCreateAsync($"explore:brand:{brand.Id}", async innerCt =>
            (await db.QueryAsync<CategoryRow>(new CommandDefinition(
                "sp_ListExploreCategories", new { BrandId = brand.Id }, commandType: CommandType.StoredProcedure, cancellationToken: innerCt)))
            .Select(row => new ExploreCategoryDto
            {
                Name = row.Name,
                PaintCount = row.PaintCount,
                SampleHexCodes = row.SampleHexCodes is null ? [] : row.SampleHexCodes.Split(',')
            }).ToArray(), ct);

        return Result<ExploreBrandPageDto>.Success(new(brand, categories));
    }
}

public sealed class GetExploreBrandEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/explore/brands/{id:int}", async (int id, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<ExploreBrandPageDto>>(new GetExploreBrandQuery(id), ct))
                .ToCacheableHttpResult(isPersonal: false))
            .WithName("GetExploreBrand")
            .WithTags("Explore")
            .WithSummary("A brand and its categories with paint counts and preview colors: the second level of Explore")
            .Produces<ExploreBrandPageDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
