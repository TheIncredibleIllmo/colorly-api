using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Admin;

public sealed record ListCatalogImportsQuery(int Take, int Skip = 0) : IQuery;

public sealed class ListCatalogImportsValidator : AbstractValidator<ListCatalogImportsQuery>
{
    public const int MaxTake = 50;

    public ListCatalogImportsValidator()
    {
        RuleFor(query => query.Take).InclusiveBetween(1, MaxTake).OverridePropertyName("take");
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0).OverridePropertyName("skip");
    }
}

public static class ListCatalogImportsHandler
{
    /// <summary>The newest imports first (skip pages back to older ones). Failed rows are left out (Errors is empty); GET one import for them.</summary>
    public static async Task<Result<IReadOnlyList<CatalogImportDto>>> Handle(ListCatalogImportsQuery query, IDbConnection db, CancellationToken ct)
    {
        var summaries = await db.QueryAsync<GetCatalogImportHandler.Summary>(new CommandDefinition(
            "sp_ListCatalogImports", new { query.Take, query.Skip }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        IReadOnlyList<CatalogImportDto> imports = [.. summaries.Select(summary => new CatalogImportDto(
            summary.Id,
            summary.FileName,
            DateTime.SpecifyKind(summary.CreatedAt, DateTimeKind.Utc), // stored as UTC
            summary.UploadedByEmail,
            GetCatalogImportHandler.Status(summary),
            summary.TotalRows,
            summary.Succeeded,
            summary.Failed,
            summary.CancelledRows,
            []))];
        return Result<IReadOnlyList<CatalogImportDto>>.Success(imports);
    }
}

public sealed class ListCatalogImportsEndpoint : IAdminEndpoint
{
    public const int DefaultTake = 20;

    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/paints/imports", async (int? take, int? skip, IValidator<ListCatalogImportsQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new ListCatalogImportsQuery(take ?? DefaultTake, skip ?? 0);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListCatalogImportsHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("ListCatalogImports")
            .WithTags("Admin")
            .WithSummary("The newest catalog imports with their progress and who uploaded them; skip pages back to older ones (Admin)")
            .Produces<IReadOnlyList<CatalogImportDto>>()
            .ProducesValidationProblem();
}
