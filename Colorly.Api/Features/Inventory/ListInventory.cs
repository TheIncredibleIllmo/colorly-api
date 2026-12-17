using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;
using Wolverine;

namespace Colorly.Api.Features.Inventory;

public sealed record ListInventoryQuery(string UserId, int Skip, int Take) : IQuery;

public sealed record InventoryItemDto
{
    public required int PaintId { get; init; }
    public required string Name { get; init; }
    public required string Brand { get; init; }
    public string? BrandCode { get; init; }
    public string? Category { get; init; }
    public required string HexCode { get; init; }
    public required bool IsDiscontinued { get; init; }
    public required bool IsFavorite { get; init; }
    public required DateTime AddedAt { get; init; }
}

public sealed record PaginatedInventory(IReadOnlyList<InventoryItemDto> Items, int Total);

public sealed class ListInventoryValidator : AbstractValidator<ListInventoryQuery>
{
    public ListInventoryValidator()
    {
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class ListInventoryHandler
{
    public static async Task<Result<PaginatedInventory>> Handle(ListInventoryQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListInventory", new { query.UserId, query.Skip, query.Take },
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
        app.MapGet("/users/me/inventory", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct, int skip = 0, int take = 50) =>
                (await bus.InvokeAsync<Result<PaginatedInventory>>(new ListInventoryQuery(user.UserId(), skip, take), ct)).ToHttpResult())
            .WithName("ListInventory")
            .WithTags("Existences")
            .WithSummary("Your Existences (paints you own), most recently added first")
            .Produces<PaginatedInventory>()
            .ProducesValidationProblem();
}
