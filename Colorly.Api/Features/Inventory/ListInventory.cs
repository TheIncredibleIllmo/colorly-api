using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Filters;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Inventory;

/// <summary>Your Existences with the filters Explore has, plus Favorite (true: only favorites, false: only the others).</summary>
public sealed record ListInventoryQuery : PaintFilter
{
    public required string UserId { get; init; }
    public int? BrandId { get; init; }
    public bool? Favorite { get; init; }

    public async Task<DynamicParameters> ToParametersAsync(IPaintSearch search, CancellationToken ct)
    {
        var parameters = ToParameters();
        await ApplyTextSearchAsync(parameters, search, BrandId, null, ct);
        parameters.Add("UserId", UserId);
        parameters.Add("BrandId", BrandId);
        parameters.Add("Favorite", Favorite);
        return parameters;
    }
}

public sealed record InventoryItemDto
{
    public required int PaintId { get; init; }
    public required string Name { get; init; }
    public string? NameEs { get; init; }
    public required string Brand { get; init; }
    public string? BrandCode { get; init; }
    public string? Category { get; init; }
    public string? Finish { get; init; }
    public string? ColorFamily { get; init; }
    public string? HexCode { get; init; }
    public required bool IsDiscontinued { get; init; }
    public required bool IsFavorite { get; init; }
    public required DateTime AddedAt { get; init; }

    /// <summary>How many pots of this paint you own.</summary>
    public required int Quantity { get; init; }

    /// <summary>You marked it as running low.</summary>
    public required bool IsLow { get; init; }
}

public sealed record PaginatedInventory(IReadOnlyList<InventoryItemDto> Items, int Total);

public sealed class ListInventoryValidator : PaintFilterValidator<ListInventoryQuery>
{
    public ListInventoryValidator() => RuleFor(query => query.BrandId).GreaterThan(0);
}

public static class ListInventoryHandler
{
    public static async Task<Result<PaginatedInventory>> Handle(ListInventoryQuery query, IDbConnection db, IPaintSearch search, CancellationToken ct)
    {
        var parameters = await query.ToParametersAsync(search, ct);
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListInventory", parameters,
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<InventoryItemDto>())
            .Select(item => item with { AddedAt = DateTime.SpecifyKind(item.AddedAt, DateTimeKind.Utc) }) // stored as UTC
            .ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedInventory>.Success(new(items, total));
    }
}

public sealed class ListInventoryEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/users/me/inventory", async (
                ClaimsPrincipal user, IValidator<ListInventoryQuery> validator, IDbConnection db, IPaintSearch search, CancellationToken ct,
                int? brandId = null, string? category = null, string? q = null, string? finish = null, string? colorFamily = null,
                bool? discontinued = null, bool? favorite = null, string? sort = null, int skip = 0, int take = 50) =>
            {
                var query = new ListInventoryQuery
                {
                    UserId = user.UserId(),
                    BrandId = brandId,
                    Category = category,
                    Q = q,
                    Finish = finish,
                    ColorFamily = colorFamily,
                    Discontinued = discontinued,
                    Favorite = favorite,
                    Sort = sort,
                    Skip = skip,
                    Take = take
                };
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListInventoryHandler.Handle(query, db, search, ct)).ToHttpResult();
            })
            .WithName("ListInventory")
            .WithTags("Existences")
            .WithSummary("Your Existences (paints you own), filtered like Explore; most recently added first unless sorted")
            .Produces<PaginatedInventory>()
            .ProducesValidationProblem();
}
