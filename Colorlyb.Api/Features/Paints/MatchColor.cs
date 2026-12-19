using System.Data;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.RateLimiting;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Paints;

/// <summary>The color read from a photo. All three channels are required, so a missing one is not read as 0.</summary>
public sealed record MatchColorQuery : IQuery
{
    public required int R { get; init; }
    public required int G { get; init; }
    public required int B { get; init; }
}

public sealed class MatchColorValidator : AbstractValidator<MatchColorQuery>
{
    public MatchColorValidator()
    {
        RuleFor(query => query.R).InclusiveBetween(0, 255);
        RuleFor(query => query.G).InclusiveBetween(0, 255);
        RuleFor(query => query.B).InclusiveBetween(0, 255);
    }
}

public static class MatchColorHandler
{
    private const int Matches = 10;

    public static async Task<Result<IReadOnlyList<PaintMatchDto>>> Handle(MatchColorQuery query, IDbConnection db, CancellationToken ct)
    {
        var matches = await db.QueryAsync<PaintMatchDto>(new CommandDefinition(
            "sp_FindEquivalentPaints",
            new { RgbR = query.R, RgbG = query.G, RgbB = query.B, Take = Matches },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<IReadOnlyList<PaintMatchDto>>.Success([.. matches]);
    }
}

public sealed class MatchColorEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/match-color", async (MatchColorQuery query, IValidator<MatchColorQuery> validator, IDbConnection db, CancellationToken ct) =>
                await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await MatchColorHandler.Handle(query, db, ct)).ToHttpResult())
            .RequireRateLimiting(RateLimitSetup.MatchColor)
            .WithName("MatchColor")
            .WithTags("Paints")
            .WithSummary("The closest paints to a color, across all brands")
            .Produces<IReadOnlyList<PaintMatchDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
