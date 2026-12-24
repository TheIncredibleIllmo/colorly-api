using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Colors;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Results;
using Colorly.Core;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

/// <summary>A palette: the color wheel's, or the colors picked on a photo. OwnedOnly looks only in the caller's Existences.</summary>
public sealed record MatchColorsQuery : IQuery
{
    public const int MaxColors = 12;
    public const int MaxTake = 5;

    /// <summary>Each as #RRGGBB.</summary>
    public required IReadOnlyList<string> Colors { get; init; }
    public bool OwnedOnly { get; init; }
    public int? BrandId { get; init; }
    public int Take { get; init; } = 3;

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

/// <summary>The closest paints to one of the colors sent, nearest first.</summary>
public sealed record ColorMatchesDto(string HexCode, IReadOnlyList<PaintMatchDto> Matches);

public sealed class MatchColorsValidator : AbstractValidator<MatchColorsQuery>
{
    public MatchColorsValidator()
    {
        RuleFor(query => query.Colors)
            .NotEmpty()
            .Must(colors => colors is not { Count: > MatchColorsQuery.MaxColors })
            .WithMessage($"Send at most {MatchColorsQuery.MaxColors} colors.");
        RuleForEach(query => query.Colors)
            .Must(color => HexColor.TryParse(color, out _, out _, out _))
            .WithMessage("Each color must be written as #RRGGBB.");
        RuleFor(query => query.BrandId).GreaterThan(0);
        RuleFor(query => query.Take).InclusiveBetween(1, MatchColorsQuery.MaxTake);
    }
}

public static class MatchColorsHandler
{
    public static async Task<Result<IReadOnlyList<ColorMatchesDto>>> Handle(MatchColorsQuery query, CatalogColors colors, CancellationToken ct)
    {
        var targets = query.Colors.Select(color =>
        {
            HexColor.TryParse(color, out var r, out var g, out var b);
            return ColorMath.ToLab(r, g, b);
        });
        Func<CatalogColor, bool>? ofBrand = query.BrandId is { } brandId ? paint => paint.BrandId == brandId : null;
        var matches = await colors.NearestAsync([.. targets], query.Take, ct, query.UserId, query.OwnedOnly, ofBrand);
        return Result<IReadOnlyList<ColorMatchesDto>>.Success(
            [.. query.Colors.Zip(matches, (color, found) => new ColorMatchesDto(color.ToUpperInvariant(), found))]);
    }
}

public sealed class MatchColorsEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/match-colors", async (MatchColorsQuery query, ClaimsPrincipal user, IValidator<MatchColorsQuery> validator, CatalogColors colors, CancellationToken ct) =>
            {
                query = query with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await MatchColorsHandler.Handle(query, colors, ct)).ToHttpResult();
            })
            .RequireRateLimiting(RateLimitSetup.MatchColors)
            .WithName("MatchColors")
            .WithTags("Paints")
            .WithSummary("The closest paints to each color of a palette (up to 12), across all brands, one brand, or only in your Existences")
            .Produces<IReadOnlyList<ColorMatchesDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
