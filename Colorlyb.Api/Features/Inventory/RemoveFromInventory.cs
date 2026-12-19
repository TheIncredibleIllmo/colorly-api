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

public sealed record RemoveFromInventoryCommand(string UserId, int PaintId) : ICommand;

public sealed class RemoveFromInventoryValidator : AbstractValidator<RemoveFromInventoryCommand>
{
    public RemoveFromInventoryValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

public static class RemoveFromInventoryHandler
{
    public static async Task<Result<Unit>> Handle(RemoveFromInventoryCommand command, IDbConnection db, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition(
            "sp_RemoveFromInventory", new { command.UserId, command.PaintId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<Unit>.Success(default);
    }
}

public sealed class RemoveFromInventoryEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/users/me/inventory/{paintId:int}", async (int paintId, ClaimsPrincipal user, IValidator<RemoveFromInventoryCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new RemoveFromInventoryCommand(user.UserId(), paintId);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await RemoveFromInventoryHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("RemoveFromInventory")
            .WithTags("Existences")
            .WithSummary("Remove a paint from your Existences (a paint that isn't there is fine; favorites are untouched)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();
}
