using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;

namespace Colorly.Api.Features.Admin;

/// <summary>How many imports <see cref="ListCatalogImportsQuery"/> can page through, so the list can say "Page 1 of N".</summary>
public sealed record CountCatalogImportsQuery : IQuery;

public sealed record ImportCountDto(int Total);

public static class CountCatalogImportsHandler
{
    public static async Task<Result<ImportCountDto>> Handle(IDbConnection db, CancellationToken ct)
    {
        var total = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "sp_CountCatalogImports", commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return Result<ImportCountDto>.Success(new ImportCountDto(total));
    }
}

public sealed class CountCatalogImportsEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/paints/imports/count", async (IDbConnection db, CancellationToken ct) =>
                (await CountCatalogImportsHandler.Handle(db, ct)).ToHttpResult())
            .WithName("CountCatalogImports")
            .WithTags("Admin")
            .WithSummary("How many catalog imports there are, for \"Page 1 of N\" (Admin)")
            .Produces<ImportCountDto>();
}
