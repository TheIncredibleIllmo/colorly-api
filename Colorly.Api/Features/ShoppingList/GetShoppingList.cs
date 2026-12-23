using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.ShoppingList;

public sealed record GetShoppingListQuery(string UserId, int Skip, int Take) : IQuery;

public sealed record ShoppingListItemDto
{
    public required int PaintId { get; init; }
    public required string Name { get; init; }
    public string? NameEs { get; init; }
    public required string Brand { get; init; }
    public string? BrandCode { get; init; }
    public string? Category { get; init; }
    public string? Finish { get; init; }
    public string? HexCode { get; init; }
    public required bool IsDiscontinued { get; init; }

    /// <summary>How many pots to buy.</summary>
    public required int Quantity { get; init; }

    public required DateTime AddedAt { get; init; }

    /// <summary>How many pots you own already; 0 when the paint is not in your Existences.</summary>
    public required int PotsOwned { get; init; }

    /// <summary>You own it and marked it as running low.</summary>
    public required bool IsLow { get; init; }
}

public sealed record PaginatedShoppingList(IReadOnlyList<ShoppingListItemDto> Items, int Total);

public sealed class GetShoppingListValidator : AbstractValidator<GetShoppingListQuery>
{
    public GetShoppingListValidator()
    {
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class GetShoppingListHandler
{
    public static async Task<Result<PaginatedShoppingList>> Handle(GetShoppingListQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListShoppingList", new { query.UserId, query.Skip, query.Take },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<ShoppingListItemDto>())
            .Select(item => item with { AddedAt = DateTime.SpecifyKind(item.AddedAt, DateTimeKind.Utc) }) // stored as UTC
            .ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedShoppingList>.Success(new(items, total));
    }
}

public sealed class GetShoppingListEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/users/me/shopping-list", async (ClaimsPrincipal user, IValidator<GetShoppingListQuery> validator, IDbConnection db,
                CancellationToken ct, int skip = 0, int take = 50) =>
            {
                var query = new GetShoppingListQuery(user.UserId(), skip, take);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetShoppingListHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("GetShoppingList")
            .WithTags("Shopping list")
            .WithSummary("Your shopping list, by brand and code")
            .Produces<PaginatedShoppingList>()
            .ProducesValidationProblem();
}
