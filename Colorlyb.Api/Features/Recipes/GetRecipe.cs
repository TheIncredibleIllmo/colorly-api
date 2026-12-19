using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using FluentValidation;

namespace Colorlyb.Api.Features.Recipes;

public sealed record GetRecipeQuery(int Id, string UserId, bool IsAdmin) : IQuery;

public sealed class GetRecipeValidator : AbstractValidator<GetRecipeQuery>
{
    public GetRecipeValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class GetRecipeHandler
{
    public static async Task<Result<RecipeDto>> Handle(GetRecipeQuery query, IDbConnection db, CancellationToken ct)
    {
        var recipe = await RecipeData.GetAsync(db, query.Id, query.UserId, query.IsAdmin, ct);
        return recipe is null ? Result<RecipeDto>.Failure(RecipeData.NotFound) : Result<RecipeDto>.Success(recipe);
    }
}

public sealed class GetRecipeEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/recipes/{id:int}", async (int id, ClaimsPrincipal user, IValidator<GetRecipeQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new GetRecipeQuery(id, user.UserId(), user.IsInRole(AuthPolicies.AdminRole));
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetRecipeHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("GetRecipe")
            .WithTags("Recipes")
            .WithSummary("One of your recipes (someone else's is 404; an Admin can read any)")
            .Produces<RecipeDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
