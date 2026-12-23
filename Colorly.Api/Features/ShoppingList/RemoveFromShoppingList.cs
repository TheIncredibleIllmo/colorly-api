using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.ShoppingList;

public sealed record RemoveFromShoppingListCommand(string UserId, int PaintId) : ICommand;

public sealed class RemoveFromShoppingListValidator : AbstractValidator<RemoveFromShoppingListCommand>
{
    public RemoveFromShoppingListValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

public static class RemoveFromShoppingListHandler
{
    public static async Task<Result<Unit>> Handle(RemoveFromShoppingListCommand command, IDbConnection db, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition(
            "sp_RemoveFromShoppingList", new { command.UserId, command.PaintId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<Unit>.Success(default);
    }
}

public sealed class RemoveFromShoppingListEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/users/me/shopping-list/{paintId:int}", async (int paintId, ClaimsPrincipal user, IValidator<RemoveFromShoppingListCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new RemoveFromShoppingListCommand(user.UserId(), paintId);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await RemoveFromShoppingListHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("RemoveFromShoppingList")
            .WithTags("Shopping list")
            .WithSummary("Take a paint off your shopping list (a paint that isn't there is fine)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();
}
