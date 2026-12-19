using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Paints;

public sealed record UnfavoritePaintCommand(string UserId, int PaintId) : ICommand;

public sealed class UnfavoritePaintValidator : AbstractValidator<UnfavoritePaintCommand>
{
    public UnfavoritePaintValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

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
        app.MapDelete("/users/me/favorite-paints/{paintId:int}", async (int paintId, ClaimsPrincipal user, IValidator<UnfavoritePaintCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new UnfavoritePaintCommand(user.UserId(), paintId);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UnfavoritePaintHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("UnfavoritePaint")
            .WithTags("Favorites")
            .WithSummary("Remove a paint from your favorites (a paint that isn't one is fine)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();
}
