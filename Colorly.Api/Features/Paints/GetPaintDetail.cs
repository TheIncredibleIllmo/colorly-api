using System.Data;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Paints;

public sealed record GetPaintDetailQuery(int Id) : IQuery;

public sealed record PaintEquivalencyDto(int EquivalentPaintId, string Name, string Brand, int ConfidencePercent);

public sealed record PaintDetailDto : PaintDto
{
    public IReadOnlyList<PaintEquivalencyDto> TopEquivalencies { get; init; } = [];
}

public static class GetPaintDetailHandler
{
    private sealed record EquivalencyRow
    {
        public int EquivalentPaintId { get; init; }
        public string EquivalentPaintName { get; init; } = "";
        public string EquivalentPaintBrand { get; init; } = "";
        public int ConfidencePercent { get; init; }
    }

    public static async Task<Result<PaintDetailDto>> Handle(GetPaintDetailQuery query, IDbConnection db, CancellationToken ct)
    {
        var paint = await db.QuerySingleOrDefaultAsync<PaintDetailDto>(new CommandDefinition(
            "sp_GetPaintById", new { PaintId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (paint is null)
            return Result<PaintDetailDto>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."));

        var equivalencies = await db.QueryAsync<EquivalencyRow>(new CommandDefinition(
            "sp_GetTopEquivalencies", new { PaintId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<PaintDetailDto>.Success(paint with
        {
            TopEquivalencies = [.. equivalencies.Select(row => new PaintEquivalencyDto(
                row.EquivalentPaintId, row.EquivalentPaintName, row.EquivalentPaintBrand, row.ConfidencePercent))]
        });
    }
}

public sealed class GetPaintDetailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints/{id:int}", async (int id, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<PaintDetailDto>>(new GetPaintDetailQuery(id), ct)).ToHttpResult())
            .WithName("GetPaintDetail")
            .WithTags("Paints")
            .WithSummary("One paint with its closest matches in other brands")
            .Produces<PaintDetailDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
