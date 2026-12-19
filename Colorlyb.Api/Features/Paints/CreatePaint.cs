using System.Data;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Colorlyb.Core;
using Colorlyb.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Paints;

public sealed record CreatePaintCommand : PaintFields, ICommand;

public sealed class CreatePaintValidator(TimeProvider time) : PaintFieldsValidator<CreatePaintCommand>(time);

public static class CreatePaintHandler
{
    public static Task<Result<PaintWithPackagesDto>> Handle(CreatePaintCommand command, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
        PaintWrites.SaveAsync(db, cache, search, "sp_CreatePaint", WithPackages(command), ct);

    private static DynamicParameters WithPackages(CreatePaintCommand command)
    {
        var parameters = new DynamicParameters(command.ToParameters());
        parameters.Add("Packages", command.PackagesTable());
        return parameters;
    }
}

public sealed class CreatePaintEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints", async (CreatePaintCommand command, IValidator<CreatePaintCommand> validator,
                IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
                await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await CreatePaintHandler.Handle(command, db, cache, search, ct)).ToHttpResult(StatusCodes.Status201Created))
            .WithName("CreatePaint")
            .WithTags("Paints")
            .WithSummary("Add a paint to the catalog (Admin)")
            .Produces<PaintWithPackagesDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
}
