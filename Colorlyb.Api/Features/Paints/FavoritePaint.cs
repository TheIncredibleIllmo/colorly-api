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

public sealed record FavoritePaintCommand(string UserId, int PaintId) : ICommand;

public sealed class FavoritePaintValidator : AbstractValidator<FavoritePaintCommand>
{
    public FavoritePaintValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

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
        app.MapPut("/users/me/favorite-paints/{paintId:int}", async (int paintId, ClaimsPrincipal user, IValidator<FavoritePaintCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new FavoritePaintCommand(user.UserId(), paintId);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await FavoritePaintHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("FavoritePaint")
            .WithTags("Favorites")
            .WithSummary("Add a paint to your favorites (adding it again does nothing)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
