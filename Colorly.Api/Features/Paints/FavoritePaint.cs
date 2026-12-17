using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Paints;

public sealed record FavoritePaintCommand(string UserId, int PaintId) : ICommand;

public static class FavoritePaintHandler
{
    public static async Task<Result<Unit>> Handle(FavoritePaintCommand command, IDbConnection db, CancellationToken ct)
    {
        var paintExists = await db.QuerySingleAsync<bool>(new CommandDefinition(
            "sp_AddFavoritePaint", new { command.UserId, command.PaintId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return paintExists
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));
    }
}

public sealed class FavoritePaintEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/users/me/favorite-paints/{paintId:int}", async (int paintId, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<Unit>>(new FavoritePaintCommand(user.UserId(), paintId), ct)).ToNoContentResult())
            .WithName("FavoritePaint")
            .WithTags("Favorites")
            .WithSummary("Add a paint to your favorites (adding it again does nothing)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
