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

public sealed record UpdateProjectCommand : ProjectFields, ICommand
{
    [JsonIgnore] // from the route
    public int Id { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

public sealed class UpdateProjectValidator : ProjectFieldsValidator<UpdateProjectCommand>
{
    public UpdateProjectValidator() => RuleFor(command => command.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class UpdateProjectHandler
{
    public static Task<Result<ProjectDto>> Handle(UpdateProjectCommand command, IDbConnection db, CancellationToken ct) =>
        ProjectData.SaveAsync(db, command, command.Id, command.UserId, ct);
}

public sealed class UpdateProjectEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/projects/{id:int}", async (int id, UpdateProjectCommand command, ClaimsPrincipal user, IValidator<UpdateProjectCommand> validator,
                IDbConnection db, CancellationToken ct) =>
            {
                command = command with { Id = id, UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UpdateProjectHandler.Handle(command, db, ct)).ToHttpResult();
            })
            .WithName("UpdateProject")
            .WithTags("Projects")
            .WithSummary("Replace your project's name, notes and steps, including which steps are done")
            .Produces<ProjectDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
