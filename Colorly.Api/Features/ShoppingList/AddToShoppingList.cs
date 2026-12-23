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

/// <summary>Quantity is the pots to buy. Null: one when the paint is new on the list, and an existing count stays.</summary>
public sealed record AddToShoppingListCommand(string UserId, int PaintId, int? Quantity = null) : ICommand;

public sealed class AddToShoppingListValidator : AbstractValidator<AddToShoppingListCommand>
{
    private const int MaxQuantity = 999;

    public AddToShoppingListValidator()
    {
        RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
        RuleFor(message => message.Quantity).InclusiveBetween(1, MaxQuantity).When(message => message.Quantity is not null).OverridePropertyName("quantity");
    }
}

public static class AddToShoppingListHandler
{
    public static async Task<Result<Unit>> Handle(AddToShoppingListCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<AddToListOutcome>(new CommandDefinition(
            "sp_AddToShoppingList", new { command.UserId, command.PaintId, command.Quantity, MaxRows = PersonalLimits.ShoppingList },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return outcome.ToResult("ShoppingList", PersonalLimits.ShoppingList);
    }
}

public sealed class AddToShoppingListEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/users/me/shopping-list/{paintId:int}", async (int paintId, int? quantity, ClaimsPrincipal user, IValidator<AddToShoppingListCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new AddToShoppingListCommand(user.UserId(), paintId, quantity);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await AddToShoppingListHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("AddToShoppingList")
            .WithTags("Shopping list")
            .WithSummary("Add a paint to your shopping list, or set how many pots to buy with ?quantity=")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
