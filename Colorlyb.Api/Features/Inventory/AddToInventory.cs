using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Inventory;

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
        var paintExists = await db.QuerySingleAsync<bool>(new CommandDefinition(
            "sp_AddToInventory", new { command.UserId, command.PaintId, command.Quantity },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return paintExists
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));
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
            .ProducesValidationProblem();
}
