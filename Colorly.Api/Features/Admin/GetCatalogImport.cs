using System.Data;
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
    int Id, string FileName, DateTime CreatedAt, string Status, int TotalRows, int Succeeded, int Failed,
    IReadOnlyList<CatalogImportError> Errors);

public static class GetCatalogImportHandler
{
    private sealed record Summary
    {
        public int Id { get; init; }
        public string FileName { get; init; } = "";
        public DateTime CreatedAt { get; init; }
        public int TotalRows { get; init; }
        public int Succeeded { get; init; }
        public int Failed { get; init; }
    }

    private sealed record FailedRow
    {
        public int RowNumber { get; init; }
        public string? BrandName { get; init; }
        public string? PaintName { get; init; }
        public string Error { get; init; } = "";
    }

    public static async Task<Result<CatalogImportDto>> Handle(GetCatalogImportQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_GetCatalogImport", new { ImportId = query.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var summary = await results.ReadSingleOrDefaultAsync<Summary>();
        if (summary is null)
            return Result<CatalogImportDto>.Failure(Error.NotFound("CatalogImport.NotFound", "The import does not exist."));

        var errors = (await results.ReadAsync<FailedRow>())
            .Select(row => new CatalogImportError(row.RowNumber, row.BrandName, row.PaintName, row.Error))
            .ToList();

        return Result<CatalogImportDto>.Success(new(
            summary.Id,
            summary.FileName,
            DateTime.SpecifyKind(summary.CreatedAt, DateTimeKind.Utc), // stored as UTC
            summary.Succeeded + summary.Failed >= summary.TotalRows ? "Completed" : "Processing",
            summary.TotalRows,
            summary.Succeeded,
            summary.Failed,
            errors));
    }
}

public sealed class GetCatalogImportEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/paints/imports/{id:int}", async (int id, IValidator<GetCatalogImportQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new GetCatalogImportQuery(id);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetCatalogImportHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("GetCatalogImport")
            .WithTags("Admin")
            .WithSummary("Import progress and failed rows (Admin)")
            .Produces<CatalogImportDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
