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

namespace Colorly.Api.Features.Inventory;

/// <summary>Delta is the pots to add; a negative one takes them away, and -1 undoes a scan.</summary>
public sealed record AdjustInventoryCommand(string UserId, int PaintId, int Delta) : ICommand;

/// <summary>How many pots you own now; 0 means the paint left your Existences.</summary>
public sealed record PotsOwnedDto(int Quantity);

public sealed class AdjustInventoryValidator : AbstractValidator<AdjustInventoryCommand>
{
    private const int MaxStep = 100;

    public AdjustInventoryValidator()
    {
        RuleFor(message => message.PaintId).GreaterThan(0).OverridePropertyName("paintId");
        RuleFor(message => message.Delta).InclusiveBetween(-MaxStep, MaxStep).NotEqual(0).OverridePropertyName("delta");
    }
}

public static class AdjustInventoryHandler
{
    private sealed record Outcome
    {
        public bool PaintExists { get; init; }
        public bool LimitReached { get; init; }
        public int Quantity { get; init; }
    }

    public static async Task<Result<PotsOwnedDto>> Handle(AdjustInventoryCommand command, IDbConnection db, CancellationToken ct)
    {
        var outcome = await db.QuerySingleAsync<Outcome>(new CommandDefinition(
            "sp_AdjustInventory", new { command.UserId, command.PaintId, command.Delta, MaxRows = PersonalLimits.Existences },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (!outcome.PaintExists)
            return Result<PotsOwnedDto>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));
        return outcome.LimitReached
            ? Result<PotsOwnedDto>.Failure(PersonalLimits.Reached("Existences", PersonalLimits.Existences))
            : Result<PotsOwnedDto>.Success(new(outcome.Quantity));
    }
}

public sealed class AdjustInventoryEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/users/me/inventory/{paintId:int}/adjust", async (int paintId, int delta, ClaimsPrincipal user, IValidator<AdjustInventoryCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new AdjustInventoryCommand(user.UserId(), paintId, delta);
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await AdjustInventoryHandler.Handle(command, db, ct)).ToHttpResult();
            })
            .WithName("AdjustInventory")
            .WithTags("Existences")
            .WithSummary("Add pots of a paint with ?delta=, or take them away with a negative one; at zero the paint leaves your Existences")
            .Produces<PotsOwnedDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
