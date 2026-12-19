using System.Data;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Explore;

public sealed record GetExploreBrandQuery(int BrandId) : IQuery;

public sealed class GetExploreBrandValidator : AbstractValidator<GetExploreBrandQuery>
{
    public GetExploreBrandValidator() => RuleFor(message => message.BrandId).GreaterThan(0).OverridePropertyName("id");
}

public static class GetExploreBrandHandler
{
    private sealed record CategoryRow
    {
        public string Name { get; init; } = "";
        public int PaintCount { get; init; }
        public string? SampleHexCodes { get; init; }
    }

    // Not in the server cache, for the same reason as the brand list (about 2 ms at 3,000 paints). One round trip
    // returns the brand (no row means 404) and its categories.
    public static async Task<Result<ExploreBrandPageDto>> Handle(GetExploreBrandQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListExploreCategories", new { query.BrandId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var brand = await results.ReadSingleOrDefaultAsync<ExploreBrandDto>();
        if (brand is null)
            return Result<ExploreBrandPageDto>.Failure(Error.NotFound("Brand.NotFound", "The brand does not exist."));

        var categories = (await results.ReadAsync<CategoryRow>()).Select(row => new ExploreCategoryDto
        {
            Name = row.Name,
            PaintCount = row.PaintCount,
            SampleHexCodes = row.SampleHexCodes is null ? [] : row.SampleHexCodes.Split(',')
        }).ToArray();
        return Result<ExploreBrandPageDto>.Success(new(brand, categories));
    }
}

public sealed class GetExploreBrandEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/explore/brands/{id:int}", async (int id, IValidator<GetExploreBrandQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new GetExploreBrandQuery(id);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetExploreBrandHandler.Handle(query, db, ct)).ToCacheableHttpResult(isPersonal: false);
            })
            .WithName("GetExploreBrand")
            .WithTags("Explore")
            .WithSummary("A brand and its categories with paint counts and preview colors: the second level of Explore")
            .Produces<ExploreBrandPageDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
