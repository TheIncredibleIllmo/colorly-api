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

namespace Colorly.Api.Features.Inventory;

/// <param name="UserId">The signed-in user.</param>
/// <param name="PaintId">The paint to add.</param>
/// <param name="Quantity">How many pots to record. Null adds one when the paint is new and leaves an existing count alone.</param>
public sealed record AddToInventoryCommand(string UserId, int PaintId, int? Quantity = null) : ICommand;

public sealed class AddToInventoryValidator : AbstractValidator<AddToInventoryCommand>
{
    /// <summary>The most pots of one paint a user can record.</summary>
    public const int MaxQuantity = 999;

    public AddToInventoryValidator()
    {
        RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
        RuleFor(message => message.Quantity).InclusiveBetween(1, MaxQuantity).When(message => message.Quantity is not null).OverridePropertyName("quantity");
    }
}

public static class AddToInventoryHandler
{
    public static async Task<Result<Unit>> Handle(AddToInventoryCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<AddToListOutcome>(new CommandDefinition(
            "sp_AddToInventory", new { command.UserId, command.PaintId, command.Quantity, MaxRows = PersonalLimits.Existences },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return outcome.ToResult("Existences", PersonalLimits.Existences);
    }
}

public sealed class AddToInventoryEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/users/me/inventory/{paintId:int}", async (int paintId, int? quantity, ClaimsPrincipal user, IValidator<AddToInventoryCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new AddToInventoryCommand(user.UserId(), paintId, quantity);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await AddToInventoryHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("AddToInventory")
            .WithTags("Existences")
            .WithSummary("Add a paint to your Existences, or set how many pots you own with ?quantity= (adding it again without a quantity does nothing)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
