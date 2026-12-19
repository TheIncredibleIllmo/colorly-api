using System.Data;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Paints;

public sealed record GetPaintDetailQuery(int Id) : IQuery;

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
    private const int Equivalents = 3;

    public static async Task<Result<PaintDetailDto>> Handle(GetPaintDetailQuery query, IDbConnection db, CancellationToken ct)
    {
        var paint = await db.QuerySingleOrDefaultAsync<PaintDetailDto>(new CommandDefinition(
            "sp_GetPaintById", new { PaintId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (paint is null)
            return Result<PaintDetailDto>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));

        // A paint with no color (a varnish, a medium) has no equivalents.
        var equivalents = paint.RgbR is null
            ? []
            : await db.QueryAsync<PaintMatchDto>(new CommandDefinition(
                "sp_FindEquivalentPaints",
                new { paint.RgbR, paint.RgbG, paint.RgbB, ExcludeBrandId = paint.BrandId, Take = Equivalents },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<PaintDetailDto>.Success(paint with
        {
            Packages = await PaintWrites.ListPackagesAsync(db, paint.Id, ct),
            TopEquivalencies = [.. equivalents]
        });
    }
}

public sealed class GetPaintDetailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints/{id:int}", async (int id, IValidator<GetPaintDetailQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new GetPaintDetailQuery(id);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetPaintDetailHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("GetPaintDetail")
            .WithTags("Paints")
            .WithSummary("One paint with its closest matches in other brands")
            .Produces<PaintDetailDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
