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

public sealed record UnfavoritePaintCommand(string UserId, int PaintId) : ICommand;

public static class UnfavoritePaintHandler
{
    public static async Task<Result<Unit>> Handle(UnfavoritePaintCommand command, IDbConnection db, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition(
            "sp_RemoveFavoritePaint", new { command.UserId, command.PaintId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<Unit>.Success(default);
    }
}

public sealed class UnfavoritePaintEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/users/me/favorite-paints/{paintId:int}", async (int paintId, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<Unit>>(new UnfavoritePaintCommand(user.UserId(), paintId), ct)).ToNoContentResult())
            .WithName("UnfavoritePaint")
            .WithTags("Favorites")
            .WithSummary("Remove a paint from your favorites (a paint that isn't one is fine)")
            .Produces(StatusCodes.Status204NoContent);
}
