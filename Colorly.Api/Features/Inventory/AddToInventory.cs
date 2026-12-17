using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Inventory;

public sealed record AddToInventoryCommand(string UserId, int PaintId) : ICommand;

public static class AddToInventoryHandler
{
    public static async Task<Result<Unit>> Handle(AddToInventoryCommand command, IDbConnection db, CancellationToken ct)
    {
        var paintExists = await db.QuerySingleAsync<bool>(new CommandDefinition(
            "sp_AddToInventory", new { command.UserId, command.PaintId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return paintExists
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));
    }
}

public sealed class AddToInventoryEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/users/me/inventory/{paintId:int}", async (int paintId, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<Unit>>(new AddToInventoryCommand(user.UserId(), paintId), ct)).ToNoContentResult())
            .WithName("AddToInventory")
            .WithTags("Existences")
            .WithSummary("Add a paint to your Existences (adding it again does nothing)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
