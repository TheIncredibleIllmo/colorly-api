using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.ShoppingList;

/// <summary>RecipeId is one of your recipes; null means all of them.</summary>
public sealed record AddRecipePaintsToShoppingListCommand(string UserId, int? RecipeId = null) : ICommand;

/// <param name="Added">Paints put on the list: needed by the recipes, not owned, and not on the list before.</param>
/// <param name="LimitReached">The list filled up before all of them fit.</param>
public sealed record RecipePaintsAddedDto(int Added, bool LimitReached);

public sealed class AddRecipePaintsToShoppingListValidator : AbstractValidator<AddRecipePaintsToShoppingListCommand>
{
    public AddRecipePaintsToShoppingListValidator() => RuleFor(message => message.RecipeId).GreaterThan(0).OverridePropertyName("recipeId");
}

public static class AddRecipePaintsToShoppingListHandler
{
    private sealed record Outcome
    {
        public bool RecipeExists { get; init; }
        public int Added { get; init; }
        public bool LimitReached { get; init; }
    }

    public static async Task<Result<RecipePaintsAddedDto>> Handle(AddRecipePaintsToShoppingListCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<Outcome>(new CommandDefinition(
            "sp_AddRecipePaintsToShoppingList", new { command.UserId, command.RecipeId, MaxRows = PersonalLimits.ShoppingList },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return outcome.RecipeExists
            ? Result<RecipePaintsAddedDto>.Success(new(outcome.Added, outcome.LimitReached))
            : Result<RecipePaintsAddedDto>.Failure(Error.NotFound("Recipe.NotFound", "The recipe does not exist."));
    }
}

public sealed class AddRecipePaintsToShoppingListEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/users/me/shopping-list/from-recipes", async (int? recipeId, ClaimsPrincipal user, IValidator<AddRecipePaintsToShoppingListCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new AddRecipePaintsToShoppingListCommand(user.UserId(), recipeId);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await AddRecipePaintsToShoppingListHandler.Handle(command, db, ct)).ToHttpResult();
            })
            .WithName("AddRecipePaintsToShoppingList")
            .WithTags("Shopping list")
            .WithSummary("Add the paints your recipes need and you don't own: one recipe with ?recipeId=, or all of them")
            .Produces<RecipePaintsAddedDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
