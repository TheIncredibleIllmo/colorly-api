using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Brands;

public sealed record ListBrandsQuery : IQuery;

public sealed record BrandDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public string? LogoUrl { get; init; }
}

public static class ListBrandsHandler
{
    public static async Task<Result<IReadOnlyList<BrandDto>>> Handle(ListBrandsQuery query, IDbConnection db, CancellationToken ct)
    {
        var brands = await db.QueryAsync<BrandDto>(new CommandDefinition(
            "sp_ListBrands", commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<IReadOnlyList<BrandDto>>.Success([.. brands]);
    }
}

public sealed class ListBrandsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/brands", async (IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<IReadOnlyList<BrandDto>>>(new ListBrandsQuery(), ct)).ToHttpResult())
            .WithName("ListBrands")
            .WithTags("Brands")
            .WithSummary("Active brands, by name")
            .Produces<IReadOnlyList<BrandDto>>();
}
