using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;

namespace Colorlyb.Api.Features.Admin;

/// <summary>Lifts a suspension: the user's next request works again, with all their data. An erased account stays erased.</summary>
public sealed record RestoreUserCommand(string UserId, string AdminId) : ICommand;

public static class RestoreUserHandler
{
    public static async Task<Result<Unit>> Handle(RestoreUserCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<string>(new CommandDefinition(
            "sp_RestoreUser", new { command.UserId, RestoredBy = command.AdminId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return outcome switch
        {
            "Restored" => Result<Unit>.Success(default),
            "Erased" => Result<Unit>.Failure(Error.Conflict("User.Erased", "The user erased their account; it cannot be restored.")),
            _ => Result<Unit>.Failure(Error.NotFound("User.NotFound", "The user does not exist.")),
        };
    }
}

public sealed class RestoreUserEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/users/{id}/restore", async (string id, ClaimsPrincipal user, IDbConnection db, CancellationToken ct) =>
                (await RestoreUserHandler.Handle(new RestoreUserCommand(id, user.UserId()), db, ct)).ToNoContentResult())
            .WithName("RestoreUser")
            .WithTags("Admin")
            .WithSummary("Restore a suspended user (Admin)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
