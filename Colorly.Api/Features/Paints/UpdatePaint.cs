using System.Data;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Colorly.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Paints;

public sealed record UpdatePaintCommand : PaintFields, ICommand
{
    [JsonIgnore] // comes from the route
    public int Id { get; init; }

    // Required, so an edit that leaves it out cannot silently restore a discontinued paint.
    public required bool IsDiscontinued { get; init; }
}

public sealed class UpdatePaintValidator : PaintFieldsValidator<UpdatePaintCommand>
{
    public UpdatePaintValidator(TimeProvider time) : base(time) =>
        RuleFor(command => command.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class UpdatePaintHandler
{
    public static Task<Result<PaintWithPackagesDto>> Handle(UpdatePaintCommand command, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct)
    {
        var parameters = new DynamicParameters(command.ToParameters());
        parameters.Add("Packages", command.PackagesTable());
        parameters.Add("OtherBarcodes", command.OtherBarcodesList());
        parameters.Add("PaintId", command.Id);
        parameters.Add("IsDiscontinued", command.IsDiscontinued);
        return PaintWrites.SaveAsync(db, cache, search, "sp_UpdatePaint", parameters, ct);
    }
}

public sealed class UpdatePaintEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/paints/{id:int}", async (int id, UpdatePaintCommand command, IValidator<UpdatePaintCommand> validator,
                IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
            {
                command = command with { Id = id };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UpdatePaintHandler.Handle(command, db, cache, search, ct)).ToHttpResult();
            })
            .WithName("UpdatePaint")
            .WithTags("Paints")
            .WithSummary("Edit, discontinue or restore a paint (Admin)")
            .Produces<PaintWithPackagesDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
