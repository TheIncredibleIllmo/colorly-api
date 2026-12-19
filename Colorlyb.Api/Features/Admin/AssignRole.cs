using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Admin;

/// <summary>The body of the request: the role to give, Painter or Admin.</summary>
public sealed record AssignRoleRequest(string Role);

/// <summary>Gives a user the Admin role, or takes it away (Painter). The role lives in Entra, so this calls Microsoft Graph.</summary>
public sealed record AssignRoleCommand(string UserId, string Role, string AdminId) : ICommand;

public sealed class AssignRoleValidator : AbstractValidator<AssignRoleCommand>
{
    public AssignRoleValidator() => RuleFor(command => command.Role)
        .Must(role => role is not null && (role.Trim().Equals(UserDtos.Painter, StringComparison.OrdinalIgnoreCase)
                                           || role.Trim().Equals(UserDtos.Admin, StringComparison.OrdinalIgnoreCase)))
        .WithMessage("The role must be Painter or Admin.");
}

public static class AssignRoleHandler
{
    public static async Task<Result<Unit>> Handle(
        AssignRoleCommand command, IDbConnection db, IIdentityAdmin identity, ILogger<AssignRoleCommand> logger, CancellationToken ct)
    {
        var makeAdmin = command.Role.Trim().Equals(UserDtos.Admin, StringComparison.OrdinalIgnoreCase);

        // An Admin who removes their own role could leave nobody able to give it back.
        if (!makeAdmin && string.Equals(command.UserId, command.AdminId, StringComparison.OrdinalIgnoreCase))
            return Result<Unit>.Failure(Error.Validation("User.Self", "You cannot take the Admin role from yourself."));

        if (!identity.IsConfigured)
            return Result<Unit>.Failure(Error.Unavailable("Role.Unavailable", "Changing roles is not available right now."));

        var user = await db.QuerySingleOrDefaultAsync<UserRow>(new CommandDefinition(
            "sp_GetUserById", new { command.UserId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (user is null || user.IsDeleted)
            return Result<Unit>.Failure(Error.NotFound("User.NotFound", "The user does not exist."));

        try
        {
            await identity.SetAdminAsync(command.UserId, makeAdmin, ct);
        }
        catch (IdentityAdminException exception)
        {
            logger.LogError(exception, "The role of user {UserId} could not be changed", command.UserId);
            return Result<Unit>.Failure(Error.Unavailable("Role.Unavailable", "Changing roles is not available right now."));
        }

        return Result<Unit>.Success(default);
    }
}

public sealed class AssignRoleEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPatch("/admin/users/{id}/role", async (string id, AssignRoleRequest request, ClaimsPrincipal user, IValidator<AssignRoleCommand> validator,
                IDbConnection db, IIdentityAdmin identity, ILogger<AssignRoleCommand> logger, CancellationToken ct) =>
            {
                var command = new AssignRoleCommand(id, request.Role, user.UserId());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await AssignRoleHandler.Handle(command, db, identity, logger, ct)).ToNoContentResult();
            })
            .WithName("AssignRole")
            .WithTags("Admin")
            .WithSummary("Give a user the Admin role, or make them a Painter (Admin). Takes effect when their token is renewed.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesValidationProblem();
}
