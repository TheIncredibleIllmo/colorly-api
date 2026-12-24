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

/// <summary>The color read from a photo. All three channels are required, so a missing one is not read as 0.</summary>
public sealed record MatchColorQuery : IQuery
{
    public required int R { get; init; }
    public required int G { get; init; }
    public required int B { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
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

    public static async Task<Result<IReadOnlyList<PaintMatchDto>>> Handle(MatchColorQuery query, CatalogColors colors, CancellationToken ct) =>
        Result<IReadOnlyList<PaintMatchDto>>.Success(
            (await colors.NearestAsync([ColorMath.ToLab(query.R, query.G, query.B)], Matches, ct, query.UserId))[0]);
}

public sealed class MatchColorEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/match-color", async (MatchColorQuery query, ClaimsPrincipal user, IValidator<MatchColorQuery> validator, CatalogColors colors, CancellationToken ct) =>
            {
                query = query with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await MatchColorHandler.Handle(query, colors, ct)).ToHttpResult();
            })
            .RequireRateLimiting(RateLimitSetup.MatchColor)
            .WithName("MatchColor")
            .WithTags("Paints")
            .WithSummary("The closest paints to a color, across all brands, each with whether it is a favorite or in your Existences")
            .Produces<IReadOnlyList<PaintMatchDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
