using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Recipes;

public sealed record ListMyRecipesQuery(string UserId, int Skip, int Take) : IQuery;

/// <summary>One recipe card. The ingredients themselves come from GET /recipes/{id}. MissingIngredients counts the lines hidden because an Admin deleted their paint.</summary>
public sealed record RecipeSummaryDto(
    int Id, string Name, string? Description, DateTime CreatedAt, DateTime? UpdatedAt,
    int IngredientCount, IReadOnlyList<string> Swatches, int MissingIngredients = 0);

public sealed record PaginatedRecipes(IReadOnlyList<RecipeSummaryDto> Items, int Total);

public sealed class ListMyRecipesValidator : AbstractValidator<ListMyRecipesQuery>
{
    public ListMyRecipesValidator()
    {
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class ListMyRecipesHandler
{
    private sealed record Row(int Id, string Name, string? Description, DateTime CreatedAt, DateTime? UpdatedAt,
        int IngredientCount, int MissingIngredients, string? HexCodes);

    public static async Task<Result<PaginatedRecipes>> Handle(ListMyRecipesQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListUserRecipes", new { query.UserId, query.Skip, query.Take },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<Row>())
            .Select(row => new RecipeSummaryDto(
                row.Id, row.Name, row.Description,
                DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc),
                row.UpdatedAt is { } updated ? DateTime.SpecifyKind(updated, DateTimeKind.Utc) : null,
                row.IngredientCount,
                row.HexCodes?.Split(',') ?? [],
                row.MissingIngredients))
            .ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedRecipes>.Success(new(items, total));
    }
}

public sealed class ListMyRecipesEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/recipes", async (ClaimsPrincipal user, IValidator<ListMyRecipesQuery> validator, IDbConnection db,
                CancellationToken ct, int skip = 0, int take = 20) =>
            {
                var query = new ListMyRecipesQuery(user.UserId(), skip, take);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListMyRecipesHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("ListMyRecipes")
            .WithTags("Recipes")
            .WithSummary("Your recipes, newest first")
            .Produces<PaginatedRecipes>()
            .ProducesValidationProblem();
}
