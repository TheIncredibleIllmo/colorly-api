using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

public sealed record GetProjectQuery(int Id, string UserId) : IQuery;

public sealed class GetProjectValidator : AbstractValidator<GetProjectQuery>
{
    public GetProjectValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class GetProjectHandler
{
    public static async Task<Result<ProjectDto>> Handle(GetProjectQuery query, IDbConnection db, CancellationToken ct) =>
        await ProjectData.GetAsync(db, query.Id, query.UserId, ct) is { } project
            ? Result<ProjectDto>.Success(project)
            : Result<ProjectDto>.Failure(ProjectData.NotFound);
}

public sealed class GetProjectEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/projects/{id:int}", async (int id, ClaimsPrincipal user, IValidator<GetProjectQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new GetProjectQuery(id, user.UserId());
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await GetProjectHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("GetProject")
            .WithTags("Projects")
            .WithSummary("One of your projects with its steps (someone else's is 404)")
            .Produces<ProjectDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
