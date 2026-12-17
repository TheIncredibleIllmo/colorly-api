using System.Data;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;
using Wolverine;

namespace Colorly.Api.Features.Paints;

public sealed record SearchPaintsQuery(string? Brand, string? Category, int Skip, int Take) : IQuery;

public sealed record PaginatedPaints(IReadOnlyList<PaintDto> Items, int Total);

public sealed class SearchPaintsValidator : AbstractValidator<SearchPaintsQuery>
{
    public SearchPaintsValidator()
    {
        RuleFor(query => query.Brand).MaximumLength(200);
        RuleFor(query => query.Category).MaximumLength(64);
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class SearchPaintsHandler
{
    public static async Task<Result<PaginatedPaints>> Handle(SearchPaintsQuery query, IDbConnection db, CancellationToken ct)
    {
        var parameters = new
        {
            Brand = string.IsNullOrWhiteSpace(query.Brand) ? null : query.Brand.Trim(),
            Category = string.IsNullOrWhiteSpace(query.Category) ? null : query.Category.Trim(),
            query.Skip,
            query.Take
        };
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListPaints", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<PaintDto>()).ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedPaints>.Success(new(items, total));
    }
}

public sealed class SearchPaintsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints", async (IMessageBus bus, CancellationToken ct, string? brand = null, string? category = null, int skip = 0, int take = 20) =>
                (await bus.InvokeAsync<Result<PaginatedPaints>>(new SearchPaintsQuery(brand, category, skip, take), ct)).ToHttpResult())
            .WithName("SearchPaints")
            .WithTags("Paints")
            .WithSummary("Paints in the catalog, optionally for one brand and one of its categories")
            .Produces<PaginatedPaints>()
            .ProducesValidationProblem();
}
