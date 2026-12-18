using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Paints;

public sealed record CreatePaintCommand : PaintFields, ICommand;

public sealed class CreatePaintValidator(TimeProvider time) : PaintFieldsValidator<CreatePaintCommand>(time);

public static class CreatePaintHandler
{
    public static Task<Result<PaintDto>> Handle(CreatePaintCommand command, IDbConnection db, ICatalogCache cache, CancellationToken ct) =>
        PaintWrites.SaveAsync(db, cache, "sp_CreatePaint", new DynamicParameters(command.ToParameters()), ct);
}

public sealed class CreatePaintEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints", async (CreatePaintCommand command, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<PaintDto>>(command, ct)).ToHttpResult(StatusCodes.Status201Created))
            .WithName("CreatePaint")
            .WithTags("Paints")
            .WithSummary("Add a paint to the catalog (Admin)")
            .Produces<PaintDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
}
