using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;

namespace Colorly.Api.Features.Brands;

public sealed record ListAdminBrandsQuery : IQuery;

public static class ListAdminBrandsHandler
{
    /// <summary>Every brand by name, the retired ones (IsActive false) too: what an Admin edits.</summary>
    public static async Task<Result<IReadOnlyList<BrandAdminDto>>> Handle(ListAdminBrandsQuery query, IDbConnection db, CancellationToken ct)
    {
        var brands = await db.QueryAsync<BrandAdminDto>(new CommandDefinition(
            "sp_ListBrands", new { ActiveOnly = false }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<IReadOnlyList<BrandAdminDto>>.Success([.. brands]);
    }
}

public sealed class ListAdminBrandsEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/brands", async (IDbConnection db, CancellationToken ct) =>
                (await ListAdminBrandsHandler.Handle(new ListAdminBrandsQuery(), db, ct)).ToHttpResult())
            .WithName("ListAdminBrands")
            .WithTags("Admin")
            .WithSummary("All brands, retired ones included (Admin)")
            .Produces<IReadOnlyList<BrandAdminDto>>();
}
