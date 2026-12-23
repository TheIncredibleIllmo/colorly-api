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

public sealed record BuyShoppingListItemCommand(string UserId, int PaintId) : ICommand;

/// <summary>How many pots of the paint you own now.</summary>
public sealed record BoughtDto(int PotsOwned);

public sealed class BuyShoppingListItemValidator : AbstractValidator<BuyShoppingListItemCommand>
{
    public BuyShoppingListItemValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

public static class BuyShoppingListItemHandler
{
    private sealed record Outcome
    {
        public bool WasOnList { get; init; }
        public bool LimitReached { get; init; }
        public int Quantity { get; init; }
    }

    public static async Task<Result<BoughtDto>> Handle(BuyShoppingListItemCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<Outcome>(new CommandDefinition(
            "sp_BuyShoppingListItem", new { command.UserId, command.PaintId, MaxRows = PersonalLimits.Existences },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (!outcome.WasOnList)
            return Result<BoughtDto>.Failure(Error.NotFound("ShoppingList.NotFound", "The paint is not on your shopping list."));
        return outcome.LimitReached
            ? Result<BoughtDto>.Failure(PersonalLimits.Reached("Existences", PersonalLimits.Existences))
            : Result<BoughtDto>.Success(new(outcome.Quantity));
    }
}

public sealed class BuyShoppingListItemEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/users/me/shopping-list/{paintId:int}/bought", async (int paintId, ClaimsPrincipal user, IValidator<BuyShoppingListItemCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new BuyShoppingListItemCommand(user.UserId(), paintId);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await BuyShoppingListItemHandler.Handle(command, db, ct)).ToHttpResult();
            })
            .WithName("BuyShoppingListItem")
            .WithTags("Shopping list")
            .WithSummary("Bought: take the paint off your shopping list and add its pots to your Existences")
            .Produces<BoughtDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
