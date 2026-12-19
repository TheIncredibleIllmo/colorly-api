using System.Data;
using System.Security.Claims;
using System.Text.Json;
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

/// <summary>Soft-deletes several paints at once (sp_DeletePaints). Deleted paints leave every list and the search.</summary>
public sealed record DeletePaintsCommand(IReadOnlyList<int> Ids, string AdminId) : ICommand;

public sealed class DeletePaintsValidator : AbstractValidator<DeletePaintsCommand>
{
    /// <summary>The most paints one request may delete. The admin table shows 20 to 50 rows a page, so more is a mistake.</summary>
    public const int MaxPaints = 200;

    public DeletePaintsValidator()
    {
        RuleFor(message => message.Ids)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxPaints).WithMessage($"At most {MaxPaints} paints can be deleted at once.");
        RuleForEach(message => message.Ids).GreaterThan(0);
    }
}

/// <param name="Deleted">The paints deleted now.</param>
/// <param name="NotDeleted">The requested paints that do not exist or were already deleted.</param>
public sealed record PaintsDeleted(IReadOnlyList<int> Deleted, IReadOnlyList<int> NotDeleted);

public static class DeletePaintsHandler
{
    public static async Task<Result<PaintsDeleted>> Handle(DeletePaintsCommand command, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(command.Ids.Distinct().ToArray());

        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_DeletePaints", new { PaintIdsJson = json }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var deleted = (await results.ReadAsync<int>()).ToList();
        var notDeleted = (await results.ReadAsync<int>()).ToList();

        if (deleted.Count > 0)
        {
            // Explore pages and counts no longer include these paints.
            await cache.InvalidateAsync(ct);
            // The index follows SQL Server: the deleted paints are removed from it. A failure is logged and healed by a reindex.
            await search.SyncAsync(deleted, ct);
        }

        return Result<PaintsDeleted>.Success(new(deleted, notDeleted));
    }
}

public sealed class DeletePaintsEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/paints/delete", async (
                DeletePaintsCommand command, ClaimsPrincipal user, IValidator<DeletePaintsCommand> validator,
                IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
            {
                var admin = command with { AdminId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(admin, ct)
                    ?? (await DeletePaintsHandler.Handle(admin, db, cache, search, ct)).ToHttpResult();
            })
            .WithName("DeletePaints")
            .WithTags("Admin")
            .WithSummary("Soft-delete paints (Admin). Returns which were deleted and which were not found or already deleted.")
            .Produces<PaintsDeleted>()
            .ProducesValidationProblem();
}
