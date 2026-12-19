using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Admin;

/// <summary>Stops a catalog import and undoes what it already did (see sp_CancelCatalogImport).</summary>
public sealed record CancelCatalogImportCommand(int Id, string AdminId) : ICommand;

public sealed class CancelCatalogImportValidator : AbstractValidator<CancelCatalogImportCommand>
{
    public CancelCatalogImportValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

/// <param name="ImportId">The import that was cancelled.</param>
/// <param name="RolledBackRows">How many imported rows were undone. The same number when the import was already cancelled.</param>
/// <param name="AlreadyCancelled">true when an earlier cancel had already done the work; nothing changed this time.</param>
public sealed record CatalogImportCancelled(int ImportId, int RolledBackRows, bool AlreadyCancelled);

public static class CancelCatalogImportHandler
{
    private sealed record Outcome(bool Found, bool AlreadyCancelled, int RolledBackRows);

    public static async Task<Result<CatalogImportCancelled>> Handle(
        CancelCatalogImportCommand command, IDbConnection db, IPaintSearch search, ICatalogCache cache, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_CancelCatalogImport", new { ImportId = command.Id, UserId = command.AdminId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var outcome = await results.ReadSingleAsync<Outcome>();
        if (!outcome.Found)
            return Result<CatalogImportCancelled>.Failure(Error.NotFound("CatalogImport.NotFound", "The import does not exist."));

        // The paints are back in SQL Server; the search index follows. A failure there is logged and healed by a reindex.
        var changed = (await results.ReadAsync<int>()).ToList();
        await search.SyncAsync(changed, ct);
        if (changed.Count > 0)
            await cache.InvalidateAsync(ct); // the undone paints leave Explore at once

        return Result<CatalogImportCancelled>.Success(new(command.Id, outcome.RolledBackRows, outcome.AlreadyCancelled));
    }
}

public sealed class CancelCatalogImportEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/paints/imports/{id:int}/cancel", async (
                int id, ClaimsPrincipal user, IValidator<CancelCatalogImportCommand> validator, IDbConnection db, IPaintSearch search, ICatalogCache cache, CancellationToken ct) =>
            {
                var command = new CancelCatalogImportCommand(id, user.UserId());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await CancelCatalogImportHandler.Handle(command, db, search, cache, ct)).ToHttpResult();
            })
            .WithName("CancelCatalogImport")
            .WithTags("Admin")
            .WithSummary("Cancel an import and undo what it already did (Admin)")
            .Produces<CatalogImportCancelled>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
