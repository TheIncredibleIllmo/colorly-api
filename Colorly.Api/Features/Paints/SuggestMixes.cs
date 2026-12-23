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
using Colorly.Core;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

/// <summary>The color to reach. All three channels are required, so a missing one is not read as 0.</summary>
public sealed record SuggestMixesQuery : IQuery
{
    public required int R { get; init; }
    public required int G { get; init; }
    public required int B { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

/// <summary>One paint of a mix: how many parts of it, and the same as a share of the whole, ready for a recipe.</summary>
public sealed record MixPaintDto(
    int PaintId, string Brand, string? BrandCode, string Name, string? NameEs, string HexCode, int Parts, decimal Ratio);

/// <param name="Paints">The two paints and their parts.</param>
/// <param name="ResultHex">The color the mix should give: an estimate to try on a palette.</param>
/// <param name="DeltaE">How far the estimate is from the color asked for; lower is closer.</param>
public sealed record SuggestedMixDto(IReadOnlyList<MixPaintDto> Paints, string ResultHex, double DeltaE);

/// <param name="Single">Your closest paint used alone; null when your Existences have no paint with a color.</param>
/// <param name="Mixes">Two-paint mixes that come closer than Single, best first. Often empty: then Single is the answer.</param>
public sealed record MixSuggestionsDto(PaintMatchDto? Single, IReadOnlyList<SuggestedMixDto> Mixes);

public sealed class SuggestMixesValidator : AbstractValidator<SuggestMixesQuery>
{
    public SuggestMixesValidator()
    {
        RuleFor(query => query.R).InclusiveBetween(0, 255);
        RuleFor(query => query.G).InclusiveBetween(0, 255);
        RuleFor(query => query.B).InclusiveBetween(0, 255);
    }
}

public static class SuggestMixesHandler
{
    private const int MaxMixes = 5;

    /// <summary>Parts a person can count with drops. The shares have two decimals and add up to 1, as a recipe asks.</summary>
    private static readonly (int First, int Second, decimal Ratio)[] Proportions =
        [(1, 1, 0.5m), (2, 1, 0.67m), (1, 2, 0.33m), (3, 1, 0.75m), (1, 3, 0.25m)];

    private sealed record Candidate
    {
        public int Id { get; init; }
        public string Brand { get; init; } = "";
        public string? BrandCode { get; init; }
        public string Name { get; init; } = "";
        public string? NameEs { get; init; }
        public string HexCode { get; init; } = "";
        public short RgbR { get; init; }
        public short RgbG { get; init; }
        public short RgbB { get; init; }
    }

    private sealed record Mix(Candidate First, Candidate Second, (int First, int Second, decimal Ratio) Proportion, string Hex, double DeltaE);

    public static async Task<Result<MixSuggestionsDto>> Handle(SuggestMixesQuery query, IDbConnection db, CancellationToken ct)
    {
        var target = ColorMath.ToLab(query.R, query.G, query.B);
        var single = await db.QueryFirstOrDefaultAsync<PaintMatchDto>(new CommandDefinition(
            "sp_FindPaintsNearLab", new { target.L, target.A, target.B, query.UserId, OwnedOnly = true, Take = 1 },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (single is null)
            return Result<MixSuggestionsDto>.Success(new(null, []));

        var candidates = (await db.QueryAsync<Candidate>(new CommandDefinition(
            "sp_ListMixCandidates", new { query.UserId, RgbR = query.R, RgbG = query.G, RgbB = query.B },
            commandType: CommandType.StoredProcedure, cancellationToken: ct))).ToList();

        // At most 100 paints, so 4,950 pairs in five proportions: a few milliseconds.
        List<Mix> better = [];
        for (var i = 0; i < candidates.Count; i++)
            for (var j = i + 1; j < candidates.Count; j++)
                if (BestOfPair(candidates[i], candidates[j], target) is var mix && mix.DeltaE < single.DeltaE)
                    better.Add(mix);

        return Result<MixSuggestionsDto>.Success(new(single, [.. better.OrderBy(mix => mix.DeltaE).Take(MaxMixes).Select(ToDto)]));
    }

    private static Mix BestOfPair(Candidate first, Candidate second, Lab target) =>
        Proportions.Select(proportion =>
        {
            var (r, g, b) = PaintMixer.Mix(
            [
                new(first.RgbR, first.RgbG, first.RgbB, proportion.First),
                new(second.RgbR, second.RgbG, second.RgbB, proportion.Second)
            ]);
            return new Mix(first, second, proportion, HexColor.Format(r, g, b), ColorMath.DeltaE2000(target, ColorMath.ToLab(r, g, b)));
        }).MinBy(mix => mix.DeltaE)!;

    private static SuggestedMixDto ToDto(Mix mix) => new(
        [Part(mix.First, mix.Proportion.First, mix.Proportion.Ratio), Part(mix.Second, mix.Proportion.Second, 1 - mix.Proportion.Ratio)],
        mix.Hex, Math.Round(mix.DeltaE, 2));

    private static MixPaintDto Part(Candidate paint, int parts, decimal ratio) =>
        new(paint.Id, paint.Brand, paint.BrandCode, paint.Name, paint.NameEs, paint.HexCode, parts, ratio);
}

public sealed class SuggestMixesEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/suggest-mixes", async (SuggestMixesQuery query, ClaimsPrincipal user, IValidator<SuggestMixesQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                query = query with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await SuggestMixesHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .RequireRateLimiting(RateLimitSetup.MatchColor)
            .WithName("SuggestMixes")
            .WithTags("Paints")
            .WithSummary("How to reach a color with paints you own: the closest one alone, and two-paint mixes that come closer")
            .Produces<MixSuggestionsDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
