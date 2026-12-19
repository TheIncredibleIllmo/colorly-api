using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using FluentValidation;

namespace Colorly.Api.Features.Admin;

/// <summary>Soft-deletes one paint (see DeletePaints for the rules).</summary>
public sealed record DeletePaintCommand(int Id, string AdminId) : ICommand;

public sealed class DeletePaintValidator : AbstractValidator<DeletePaintCommand>
{
    public DeletePaintValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class DeletePaintHandler
{
    public static async Task<Result<Unit>> Handle(DeletePaintCommand command, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct)
    {
        var outcome = await DeletePaintsHandler.Handle(new DeletePaintsCommand([command.Id], command.AdminId), db, cache, search, ct);
        return outcome.Value!.Deleted.Count > 0
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist or is already deleted."));
    }
}

public sealed class DeletePaintEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/admin/paints/{id:int}", async (
                int id, ClaimsPrincipal user, IValidator<DeletePaintCommand> validator,
                IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
            {
                var command = new DeletePaintCommand(id, user.UserId());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await DeletePaintHandler.Handle(command, db, cache, search, ct)).ToNoContentResult();
            })
            .WithName("DeletePaint")
            .WithTags("Admin")
            .WithSummary("Soft-delete a paint (Admin)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
