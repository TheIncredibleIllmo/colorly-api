using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Colors;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

public sealed record GetPaintDetailQuery(int Id, string? UserId = null) : IQuery;

public sealed class GetPaintDetailValidator : AbstractValidator<GetPaintDetailQuery>
{
    public GetPaintDetailValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public sealed record PaintDetailDto : PaintWithPackagesDto
{
    public IReadOnlyList<PaintMatchDto> TopEquivalencies { get; init; } = [];
}

public static class GetPaintDetailHandler
{
    private const int Equivalents = 5;

    public static async Task<Result<PaintDetailDto>> Handle(GetPaintDetailQuery query, IDbConnection db, CatalogColors colors, CancellationToken ct)
    {
        var paint = await db.QuerySingleOrDefaultAsync<PaintDetailDto>(new CommandDefinition(
            "sp_GetPaintById", new { PaintId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (paint is null)
            return Result<PaintDetailDto>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));

        // A paint with no color (a varnish, a medium) has no equivalents.
        if (paint is { RgbR: { } r, RgbG: { } g, RgbB: { } b })
            paint = paint with
            {
                TopEquivalencies = (await colors.NearestAsync([ColorMath.ToLab(r, g, b)], Equivalents, ct, query.UserId,
                    where: other => other.BrandId != paint.BrandId))[0]
            };

        return Result<PaintDetailDto>.Success(await PaintWrites.WithPackagesAsync(paint, db, ct));
    }
}

public sealed class GetPaintDetailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints/{id:int}", async (int id, ClaimsPrincipal user, IValidator<GetPaintDetailQuery> validator, IDbConnection db, CatalogColors colors, CancellationToken ct) =>
            {
                var query = new GetPaintDetailQuery(id, user.UserIdOrNull());
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetPaintDetailHandler.Handle(query, db, colors, ct)).ToHttpResult();
            })
            .WithName("GetPaintDetail")
            .WithTags("Paints")
            .WithSummary("One paint with its closest matches in other brands")
            .Produces<PaintDetailDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
