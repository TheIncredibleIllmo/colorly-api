using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

public sealed record FavoritePaintCommand(string UserId, int PaintId) : ICommand;

public sealed class FavoritePaintValidator : AbstractValidator<FavoritePaintCommand>
{
    public FavoritePaintValidator() => RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
}

public static class FavoritePaintHandler
{
    public static async Task<Result<Unit>> Handle(FavoritePaintCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<AddToListOutcome>(new CommandDefinition(
            "sp_AddFavoritePaint", new { command.UserId, command.PaintId, MaxRows = PersonalLimits.Favorites },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return outcome.ToResult("Favorites", PersonalLimits.Favorites);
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
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
