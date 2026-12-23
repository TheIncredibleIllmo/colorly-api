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

public sealed record SetLowStockCommand(string UserId, int PaintId, bool IsLow) : ICommand;

public sealed class SetLowStockValidator : AbstractValidator<SetLowStockCommand>
{
    public SetLowStockValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

public static class SetLowStockHandler
{
    public static async Task<Result<Unit>> Handle(SetLowStockCommand command, IDbConnection db, CancellationToken ct)
    {
        var owned = await db.QuerySingleAsync<bool>(new CommandDefinition(
            "sp_SetLowStock", new { command.UserId, command.PaintId, command.IsLow, MaxRows = PersonalLimits.ShoppingList },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return owned
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("Existences.NotFound", "The paint is not in your Existences."));
    }
}

public sealed class SetLowStockEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/users/me/inventory/{paintId:int}/low", async (int paintId, bool isLow, ClaimsPrincipal user, IValidator<SetLowStockCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new SetLowStockCommand(user.UserId(), paintId, isLow);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await SetLowStockHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("SetLowStock")
            .WithTags("Existences")
            .WithSummary("Mark a paint you own as running low with ?isLow=true, which also puts it on your shopping list")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
