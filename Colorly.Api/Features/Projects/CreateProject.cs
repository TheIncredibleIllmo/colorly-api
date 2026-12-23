using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

public sealed record CreateProjectCommand : ProjectFields, ICommand
{
    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

public sealed class CreateProjectValidator : ProjectFieldsValidator<CreateProjectCommand>;

public static class CreateProjectHandler
{
    public static Task<Result<ProjectDto>> Handle(CreateProjectCommand command, IDbConnection db, CancellationToken ct) =>
        ProjectData.SaveAsync(db, command, id: null, command.UserId, ct);
}

public sealed class CreateProjectEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/projects", async (CreateProjectCommand command, ClaimsPrincipal user, IValidator<CreateProjectCommand> validator,
                IDbConnection db, CancellationToken ct) =>
            {
                command = command with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await CreateProjectHandler.Handle(command, db, ct)).ToHttpResult(StatusCodes.Status201Created);
            })
            .WithName("CreateProject")
            .WithTags("Projects")
            .WithSummary("Create a painting project with its steps in order (private to you)")
            .Produces<ProjectDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
