using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

/// <summary>OwnedOnly: only paints in the caller's Existences, so it needs a user.</summary>
public sealed record GetPaintHarmoniesQuery(int Id, bool OwnedOnly = false, string? UserId = null) : IQuery;

/// <param name="Kind">Shadow, Highlight, Complementary or Triadic (twice, one for each side).</param>
/// <param name="TargetHex">The color looked for, or the nearest one a screen can show.</param>
/// <param name="Matches">The closest paints, nearest first.</param>
public sealed record HarmonyDto(string Kind, string TargetHex, IReadOnlyList<PaintMatchDto> Matches);

public sealed class GetPaintHarmoniesValidator : AbstractValidator<GetPaintHarmoniesQuery>
{
    public GetPaintHarmoniesValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class GetPaintHarmoniesHandler
{
    private const int MatchesPerColor = 3;

    public static async Task<Result<IReadOnlyList<HarmonyDto>>> Handle(GetPaintHarmoniesQuery query, IDbConnection db, CancellationToken ct)
    {
        var paint = await db.QuerySingleOrDefaultAsync<PaintDto>(new CommandDefinition(
            "sp_GetPaintById", new { PaintId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (paint is null)
            return Result<IReadOnlyList<HarmonyDto>>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));
        if (paint is not { RgbR: { } r, RgbG: { } g, RgbB: { } b })
            return Result<IReadOnlyList<HarmonyDto>>.Success([]); // a varnish or a medium has no color

        List<HarmonyDto> harmonies = [];
        foreach (var (kind, target) in ColorHarmony.For(ColorMath.ToLab(r, g, b)))
        {
            var matches = await db.QueryAsync<PaintMatchDto>(new CommandDefinition(
                "sp_FindPaintsNearLab",
                new { target.L, target.A, target.B, ExcludePaintId = paint.Id, query.UserId, query.OwnedOnly, Take = MatchesPerColor },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
            harmonies.Add(new(kind, ColorMath.ToHex(target), [.. matches]));
        }

        return Result<IReadOnlyList<HarmonyDto>>.Success(harmonies);
    }
}

public sealed class GetPaintHarmoniesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints/{id:int}/harmonies", async Task<IResult> (
                int id, ClaimsPrincipal user, IValidator<GetPaintHarmoniesQuery> validator, IDbConnection db, CancellationToken ct, bool owned = false) =>
            {
                var userId = user.UserIdOrNull();
                if (owned && userId is null)
                    return TypedResults.Unauthorized(); // "my paints" needs to know who

                var query = new GetPaintHarmoniesQuery(id, owned, userId);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetPaintHarmoniesHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .RequireRateLimiting(RateLimitSetup.MatchColor)
            .WithName("GetPaintHarmonies")
            .WithTags("Paints")
            .WithSummary("Paints for the shadow, the highlight and the contrasting colors of a paint; ?owned=true looks only in your Existences")
            .Produces<IReadOnlyList<HarmonyDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesValidationProblem();
}
