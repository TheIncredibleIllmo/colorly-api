using System.Data;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Brands;

public sealed record ListBrandCategoriesQuery(int BrandId) : IQuery;

public sealed class ListBrandCategoriesValidator : AbstractValidator<ListBrandCategoriesQuery>
{
    public ListBrandCategoriesValidator() => RuleFor(message => message.BrandId).GreaterThan(0).OverridePropertyName("id");
}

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
        app.MapGet("/brands/{id:int}/categories", async (int id, IValidator<ListBrandCategoriesQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new ListBrandCategoriesQuery(id);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListBrandCategoriesHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("ListBrandCategories")
            .WithTags("Brands")
            .WithSummary("The categories (ranges) a brand's paints are in")
            .Produces<IReadOnlyList<string>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
