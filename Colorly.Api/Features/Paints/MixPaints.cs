using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Colors;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

/// <summary>One paint of the mix and how many parts (drops) of it.</summary>
public sealed record MixPartInput(int PaintId, int Parts);

/// <summary>The paints to combine. It only computes; saving the mix is creating a recipe.</summary>
public sealed record MixPaintsQuery : IQuery
{
    public const int MinPaints = 2, MaxPaints = 6, MaxParts = 20;

    public required IReadOnlyList<MixPartInput> Paints { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

/// <param name="HexCode">The color the mix should give: an estimate to try on a palette.</param>
/// <param name="Closest">The catalog's paints nearest to that color, so a person can see if one pot already is it.</param>
public sealed record MixResultDto(string HexCode, IReadOnlyList<PaintMatchDto> Closest);

public sealed class MixPaintsValidator : AbstractValidator<MixPaintsQuery>
{
    public MixPaintsValidator()
    {
        RuleFor(query => query.Paints)
            .Must(paints => paints is { Count: >= MixPaintsQuery.MinPaints and <= MixPaintsQuery.MaxPaints })
            .WithMessage($"A mix has {MixPaintsQuery.MinPaints} to {MixPaintsQuery.MaxPaints} paints.")
            .Must(paints => paints is null || paints.Where(part => part is not null).DistinctBy(part => part.PaintId).Count() == paints.Count)
            .WithMessage("Each paint of the mix must be a different one.");
        RuleForEach(query => query.Paints).NotNull().ChildRules(part =>
        {
            part.RuleFor(p => p.PaintId).GreaterThan(0);
            part.RuleFor(p => p.Parts).InclusiveBetween(1, MixPaintsQuery.MaxParts);
        });
    }
}

public static class MixPaintsHandler
{
    private const int ClosestPaints = 3;

    public static async Task<Result<MixResultDto>> Handle(MixPaintsQuery query, CatalogColors colors, CancellationToken ct)
    {
        var catalog = (await colors.AllAsync()).ToDictionary(paint => paint.Id);
        if (query.Paints.Any(part => !catalog.ContainsKey(part.PaintId)))
            return Result<MixResultDto>.Failure(Error.Validation("Paints", "One of the paints does not exist or has no color."));

        var (r, g, b) = PaintMixer.Mix(
            [.. query.Paints.Select(part => (Paint: catalog[part.PaintId], part.Parts))
                .Select(part => new MixPart(part.Paint.RgbR, part.Paint.RgbG, part.Paint.RgbB, part.Parts))]);
        var closest = await colors.NearestAsync([ColorMath.ToLab(r, g, b)], ClosestPaints, ct, query.UserId);
        return Result<MixResultDto>.Success(new(HexColor.Format(r, g, b), closest[0]));
    }
}

public sealed class MixPaintsEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/mix", async (MixPaintsQuery query, ClaimsPrincipal user, IValidator<MixPaintsQuery> validator, CatalogColors colors, CancellationToken ct) =>
            {
                query = query with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await MixPaintsHandler.Handle(query, colors, ct)).ToHttpResult();
            })
            .WithName("MixPaints")
            .WithTags("Paints")
            .WithSummary("The color two to six paints should give when mixed, and the paints closest to it")
            .Produces<MixResultDto>()
            .ProducesValidationProblem();
}
