using System.Data;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Admin;

public sealed record ListCatalogImportsQuery(int Take) : IQuery;

public sealed class ListCatalogImportsValidator : AbstractValidator<ListCatalogImportsQuery>
{
    public const int MaxTake = 50;

    public ListCatalogImportsValidator() =>
        RuleFor(query => query.Take).InclusiveBetween(1, MaxTake).OverridePropertyName("take");
}

public static class ListCatalogImportsHandler
{
    /// <summary>The newest imports first. Failed rows are left out (Errors is empty); GET one import for them.</summary>
    public static async Task<Result<IReadOnlyList<CatalogImportDto>>> Handle(ListCatalogImportsQuery query, IDbConnection db, CancellationToken ct)
    {
        var summaries = await db.QueryAsync<GetCatalogImportHandler.Summary>(new CommandDefinition(
            "sp_ListCatalogImports", new { query.Take }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        IReadOnlyList<CatalogImportDto> imports = [.. summaries.Select(summary => new CatalogImportDto(
            summary.Id,
            summary.FileName,
            DateTime.SpecifyKind(summary.CreatedAt, DateTimeKind.Utc), // stored as UTC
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
        app.MapGet("/admin/paints/imports", async (int? take, IValidator<ListCatalogImportsQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new ListCatalogImportsQuery(take ?? DefaultTake);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListCatalogImportsHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("ListCatalogImports")
            .WithTags("Admin")
            .WithSummary("The newest catalog imports with their progress (Admin)")
            .Produces<IReadOnlyList<CatalogImportDto>>()
            .ProducesValidationProblem();
}
