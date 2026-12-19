using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;

namespace Colorlyb.Api.Features.Admin;

/// <summary>Blocks a user: every request they make is answered 403. Their data stays, so it can be restored.</summary>
public sealed record SuspendUserCommand(string UserId, string AdminId) : ICommand;

public static class SuspendUserHandler
{
    public static async Task<Result<Unit>> Handle(SuspendUserCommand command, IDbConnection db, CancellationToken ct)
    {
        if (string.Equals(command.UserId, command.AdminId, StringComparison.OrdinalIgnoreCase))
            return Result<Unit>.Failure(Error.Validation("User.Self", "You cannot suspend your own account."));

        var suspended = await db.QuerySingleAsync<int>(new CommandDefinition(
            "sp_SuspendUser", new { command.UserId, SuspendedBy = command.AdminId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return suspended > 0
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("User.NotFound", "The user does not exist."));
    }
}

public sealed class SuspendUserEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/admin/users/{id}", async (string id, ClaimsPrincipal user, IDbConnection db, CancellationToken ct) =>
                (await SuspendUserHandler.Handle(new SuspendUserCommand(id, user.UserId()), db, ct)).ToNoContentResult())
            .WithName("SuspendUser")
            .WithTags("Admin")
            .WithSummary("Suspend a user (reversible; their data is kept) (Admin)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
