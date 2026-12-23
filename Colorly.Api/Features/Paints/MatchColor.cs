using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

/// <summary>The color read from a photo. All three channels are required, so a missing one is not read as 0.</summary>
public sealed record MatchColorQuery : IQuery
{
    public required int R { get; init; }
    public required int G { get; init; }
    public required int B { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string? UserId { get; init; }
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
            new { RgbR = query.R, RgbG = query.G, RgbB = query.B, Take = Matches, query.UserId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<IReadOnlyList<PaintMatchDto>>.Success([.. matches]);
    }
}

public sealed class MatchColorEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/match-color", async (MatchColorQuery query, ClaimsPrincipal user, IValidator<MatchColorQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                query = query with { UserId = user.UserIdOrNull() };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await MatchColorHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .RequireRateLimiting(RateLimitSetup.MatchColor)
            .WithName("MatchColor")
            .WithTags("Paints")
            .WithSummary("The closest paints to a color, across all brands; signed in, each says whether it is a favorite or in your Existences")
            .Produces<IReadOnlyList<PaintMatchDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
