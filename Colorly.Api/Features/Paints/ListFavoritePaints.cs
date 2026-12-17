using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;
using Wolverine;

namespace Colorly.Api.Features.Paints;

public sealed record ListFavoritePaintsQuery(string UserId, int Skip, int Take) : IQuery;

public sealed class ListFavoritePaintsValidator : AbstractValidator<ListFavoritePaintsQuery>
{
    public ListFavoritePaintsValidator()
    {
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class ListFavoritePaintsHandler
{
    public static async Task<Result<PaginatedPaints>> Handle(ListFavoritePaintsQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListFavoritePaints", new { query.UserId, query.Skip, query.Take },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<PaintDto>()).ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedPaints>.Success(new(items, total));
    }
}

public sealed class ListFavoritePaintsEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/users/me/favorite-paints", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct, int skip = 0, int take = 20) =>
                (await bus.InvokeAsync<Result<PaginatedPaints>>(new ListFavoritePaintsQuery(user.UserId(), skip, take), ct)).ToHttpResult())
            .WithName("ListFavoritePaints")
            .WithTags("Favorites")
            .WithSummary("Your favorite paints, most recently saved first")
            .Produces<PaginatedPaints>()
            .ProducesValidationProblem();
}
