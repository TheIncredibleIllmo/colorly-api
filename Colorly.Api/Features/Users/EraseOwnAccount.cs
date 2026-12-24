using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Common.Results;
using Dapper;

namespace Colorly.Api.Features.Users;

/// <summary>The caller erases their own account: GDPR right to erasure. See docs/auth/authentication-strategy.md.</summary>
public sealed record EraseOwnAccountCommand(string UserId) : ICommand;

public static class EraseOwnAccountHandler
{
    public static async Task<Result<Unit>> Handle(
        EraseOwnAccountCommand command, IDbConnection db, IAvatarStore avatars, IProjectPhotoStore projectPhotos, IIdentityAdmin identity,
        ILogger<EraseOwnAccountCommand> logger, CancellationToken ct)
    {
        // One transaction: personal data anonymized, recipes soft-deleted, favorites and Existences deleted.
        await db.ExecuteAsync(new CommandDefinition(
            "sp_EraseUser", new { command.UserId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        // The rest is outside SQL Server. The app's own data is already gone, so a failure here is logged for
        // follow-up instead of failing a request that did erase the account.
        try
        {
            await avatars.DeleteAsync(command.UserId, keepPath: null, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Account {UserId} was erased but its profile photos could not be deleted", command.UserId);
        }

        try
        {
            await projectPhotos.DeleteAsync(command.UserId, projectId: null, name: null, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Account {UserId} was erased but its project photos could not be deleted", command.UserId);
        }

        if (!identity.IsConfigured)
        {
            logger.LogWarning("Account {UserId} was erased in the app, but Microsoft Graph is not configured: delete its Entra account by hand", command.UserId);
        }
        else
        {
            try
            {
                await identity.DeleteUserAsync(command.UserId, ct);
            }
            catch (IdentityAdminException exception)
            {
                logger.LogError(exception, "Account {UserId} was erased in the app, but its Entra account was not deleted: delete it by hand", command.UserId);
            }
        }

        return Result<Unit>.Success(default);
    }
}

public sealed class EraseOwnAccountEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/users/me", async (ClaimsPrincipal user, IDbConnection db, IAvatarStore avatars, IProjectPhotoStore projectPhotos,
                IIdentityAdmin identity, ILogger<EraseOwnAccountCommand> logger, CancellationToken ct) =>
                (await EraseOwnAccountHandler.Handle(new EraseOwnAccountCommand(user.UserId()), db, avatars, projectPhotos, identity, logger, ct))
                .ToNoContentResult())
            .WithName("EraseOwnAccount")
            .WithTags("Users")
            .WithSummary("Erase your account and your data (cannot be undone)")
            .Produces(StatusCodes.Status204NoContent);
}
