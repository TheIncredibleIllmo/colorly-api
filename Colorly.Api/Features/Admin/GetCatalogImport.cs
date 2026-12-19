using System.Data;
using System.Collections.Concurrent;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Admin;

public sealed record GetCatalogImportQuery(int Id) : IQuery;

public sealed class GetCatalogImportValidator : AbstractValidator<GetCatalogImportQuery>
{
    public GetCatalogImportValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public sealed record CatalogImportError(int RowNumber, string? BrandName, string? PaintName, string Error);

public sealed record CatalogImportDto(
    int Id, string FileName, DateTime CreatedAt, string? UploadedByEmail, string Status, int TotalRows, int Succeeded, int Failed, int CancelledRows,
    IReadOnlyList<CatalogImportError> Errors);

/// <summary>
/// The Functions host saves the imported paints, but only the API holds the catalog cache, so it never hears that an
/// import finished. The first time this process reads an import as finished it clears the cache once, so Explore and the
/// Admin list show the new paints and brands without waiting for the cache to expire.
/// </summary>
public sealed class ImportCacheFlush
{
    private const int Remembered = 500;
    private readonly ConcurrentDictionary<int, byte> flushed = new();

    /// <summary>True the first time a finished (Completed or Cancelled) import is seen; false for a running one or a repeat.</summary>
    public bool ShouldFlush(int importId, string status)
    {
        if (status is not ("Completed" or "Cancelled"))
            return false;
        if (flushed.Count >= Remembered)
            flushed.Clear(); // a repeat flush is harmless; the set only has to stay small
        return flushed.TryAdd(importId, 0);
    }
}

public static class GetCatalogImportHandler
{
    internal sealed record Summary
    {
        public int Id { get; init; }
        public string FileName { get; init; } = "";
        public DateTime CreatedAt { get; init; }
        public string? UploadedByEmail { get; init; }
        public int TotalRows { get; init; }
        public int Succeeded { get; init; }
        public int Failed { get; init; }
        public int CancelledRows { get; init; }
        public DateTime? CancelledAt { get; init; }
    }

    private sealed record FailedRow
    {
        public int RowNumber { get; init; }
        public string? BrandName { get; init; }
        public string? PaintName { get; init; }
        public string Error { get; init; } = "";
    }

    /// <summary>Processing, then Completed; after a cancel, Cancelling until every row has reported, then Cancelled.</summary>
    internal static string Status(Summary summary)
    {
        var finished = summary.Succeeded + summary.Failed + summary.CancelledRows >= summary.TotalRows;
        return summary.CancelledAt is null
            ? finished ? "Completed" : "Processing"
            : finished ? "Cancelled" : "Cancelling";
    }

    public static async Task<Result<CatalogImportDto>> Handle(
        GetCatalogImportQuery query, IDbConnection db, ICatalogCache cache, ImportCacheFlush flush, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_GetCatalogImport", new { ImportId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var summary = await results.ReadSingleOrDefaultAsync<Summary>();
        if (summary is null)
            return Result<CatalogImportDto>.Failure(Error.NotFound("CatalogImport.NotFound", "The import does not exist."));

        var errors = (await results.ReadAsync<FailedRow>())
            .Select(row => new CatalogImportError(row.RowNumber, row.BrandName, row.PaintName, row.Error))
            .ToList();

        var status = Status(summary);
        if (flush.ShouldFlush(summary.Id, status))
            await cache.InvalidateAsync(ct);

        return Result<CatalogImportDto>.Success(new(
            summary.Id,
            summary.FileName,
            DateTime.SpecifyKind(summary.CreatedAt, DateTimeKind.Utc), // stored as UTC
            summary.UploadedByEmail,
            status,
            summary.TotalRows,
            summary.Succeeded,
            summary.Failed,
            summary.CancelledRows,
            errors));
    }
}

public sealed class GetCatalogImportEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/paints/imports/{id:int}", async (
                int id, IValidator<GetCatalogImportQuery> validator, IDbConnection db, ICatalogCache cache, ImportCacheFlush flush, CancellationToken ct) =>
            {
                var query = new GetCatalogImportQuery(id);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetCatalogImportHandler.Handle(query, db, cache, flush, ct)).ToHttpResult();
            })
            .WithName("GetCatalogImport")
            .WithTags("Admin")
            .WithSummary("Import progress and failed rows (Admin)")
            .Produces<CatalogImportDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
