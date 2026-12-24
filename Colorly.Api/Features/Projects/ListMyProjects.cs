using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

public sealed record ListMyProjectsQuery(string UserId, int Skip, int Take) : IQuery;

/// <summary>
/// One project card; Swatches are the colors of its steps' paints, in order, and CoverPhotoId its first photo. The steps
/// themselves come from GET /projects/{id}.
/// </summary>
public sealed record ProjectSummaryDto(
    int Id, string Name, string? Notes, DateTime CreatedAt, DateTime? UpdatedAt, int StepCount, int DoneCount, IReadOnlyList<string> Swatches,
    int? CoverPhotoId);

public sealed record PaginatedProjects(IReadOnlyList<ProjectSummaryDto> Items, int Total);

public sealed class ListMyProjectsValidator : AbstractValidator<ListMyProjectsQuery>
{
    public ListMyProjectsValidator()
    {
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class ListMyProjectsHandler
{
    private sealed record Row(int Id, string Name, string? Notes, DateTime CreatedAt, DateTime? UpdatedAt, int StepCount, int DoneCount, string? HexCodes,
        int? CoverPhotoId);

    public static async Task<Result<PaginatedProjects>> Handle(ListMyProjectsQuery query, IDbConnection db, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListProjects", new { query.UserId, query.Skip, query.Take },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var items = (await results.ReadAsync<Row>())
            .Select(row => new ProjectSummaryDto(
                row.Id, row.Name, row.Notes, ProjectData.Utc(row.CreatedAt),
                row.UpdatedAt is { } updated ? ProjectData.Utc(updated) : null,
                row.StepCount, row.DoneCount, row.HexCodes?.Split(',') ?? [], row.CoverPhotoId))
            .ToList();
        var total = await results.ReadSingleAsync<int>();
        return Result<PaginatedProjects>.Success(new(items, total));
    }
}

public sealed class ListMyProjectsEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/projects", async (ClaimsPrincipal user, IValidator<ListMyProjectsQuery> validator, IDbConnection db,
                CancellationToken ct, int skip = 0, int take = 20) =>
            {
                var query = new ListMyProjectsQuery(user.UserId(), skip, take);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ListMyProjectsHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("ListMyProjects")
            .WithTags("Projects")
            .WithSummary("Your projects, newest first, with how many steps are done")
            .Produces<PaginatedProjects>()
            .ProducesValidationProblem();
}
