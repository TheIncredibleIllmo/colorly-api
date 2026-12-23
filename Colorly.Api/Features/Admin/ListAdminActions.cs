using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Admin;

/// <summary>The Admin audit log, newest first. AdminAuditFilter writes it.</summary>
public sealed record ListAdminActionsQuery(int Skip, int Take) : IQuery;

public sealed record AdminActionDto
{
    public required long Id { get; init; }
    public required DateTime OccurredAt { get; init; }
    public required string UserId { get; init; }

    /// <summary>Null when the account is no longer in the database.</summary>
    public string? Username { get; init; }

    /// <summary>The route's name, such as AssignRole or DeletePaints.</summary>
    public required string Action { get; init; }

    /// <summary>The address called; it holds the id of what was changed.</summary>
    public required string Path { get; init; }

    /// <summary>The HTTP answer: 2xx done, 4xx refused, 500 failed.</summary>
    public required int StatusCode { get; init; }
}

public sealed record PaginatedAdminActions(IReadOnlyList<AdminActionDto> Items, int Total);

public sealed class ListAdminActionsValidator : AbstractValidator<ListAdminActionsQuery>
{
    public ListAdminActionsValidator()
    {
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class ListAdminActionsHandler
{
    public static async Task<Result<PaginatedAdminActions>> Handle(ListAdminActionsQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListAdminActions", new { query.Skip, query.Take }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<AdminActionDto>())
            .Select(item => item with { OccurredAt = DateTime.SpecifyKind(item.OccurredAt, DateTimeKind.Utc) }) // stored as UTC
            .ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedAdminActions>.Success(new(items, total));
    }
}

public sealed class ListAdminActionsEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/actions", async (IValidator<ListAdminActionsQuery> validator, IDbConnection db, CancellationToken ct,
                int skip = 0, int take = 20) =>
            {
                var query = new ListAdminActionsQuery(skip, take);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListAdminActionsHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("ListAdminActions")
            .WithTags("Admin")
            .WithSummary("Who changed what as an Admin, newest first (Admin)")
            .Produces<PaginatedAdminActions>()
            .ProducesValidationProblem();
}
