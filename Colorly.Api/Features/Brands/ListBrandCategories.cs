using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Brands;

public sealed record ListBrandCategoriesQuery(int BrandId) : IQuery;

public static class ListBrandCategoriesHandler
{
    private sealed record BrandId
    {
        public int Id { get; init; }
    }

    public static async Task<Result<IReadOnlyList<string>>> Handle(
        ListBrandCategoriesQuery query, IDbConnection db, CancellationToken ct)
    {
        // A retired brand still has paints in the catalog, so only a brand that does not exist is a 404.
        var brands = await db.QueryAsync<BrandId>(new CommandDefinition(
            "sp_ListBrands", new { ActiveOnly = false }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (brands.All(brand => brand.Id != query.BrandId))
            return Result<IReadOnlyList<string>>.Failure(Error.NotFound("Brand.NotFound", "The brand does not exist."));

        var categories = await db.QueryAsync<string>(new CommandDefinition(
            "sp_ListBrandCategories", new { query.BrandId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return Result<IReadOnlyList<string>>.Success([.. categories]);
    }
}

public sealed class ListBrandCategoriesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/brands/{id:int}/categories", async (int id, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<IReadOnlyList<string>>>(new ListBrandCategoriesQuery(id), ct)).ToHttpResult())
            .WithName("ListBrandCategories")
            .WithTags("Brands")
            .WithSummary("The categories (ranges) a brand's paints are in")
            .Produces<IReadOnlyList<string>>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
