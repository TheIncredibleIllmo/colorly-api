using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

public sealed record DeleteProjectCommand(int Id, string UserId) : ICommand;

public sealed class DeleteProjectValidator : AbstractValidator<DeleteProjectCommand>
{
    public DeleteProjectValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class DeleteProjectHandler
{
    public static async Task<Result<Unit>> Handle(
        DeleteProjectCommand command, IDbConnection db, IProjectPhotoStore photos, ILogger<DeleteProjectCommand> logger, CancellationToken ct)
    {
        var affected = await db.QuerySingleAsync<int>(new CommandDefinition(
            "sp_DeleteProject", new { ProjectId = command.Id, command.UserId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (affected == 0)
            return Result<Unit>.Failure(ProjectData.NotFound);

        await ProjectData.DeletePicturesAsync(photos, command.UserId, command.Id, name: null, logger, ct);
        return Result<Unit>.Success(default);
    }
}

public sealed class DeleteProjectEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/projects/{id:int}", async (int id, ClaimsPrincipal user, IValidator<DeleteProjectCommand> validator, IDbConnection db,
                IProjectPhotoStore photos, ILogger<DeleteProjectCommand> logger, CancellationToken ct) =>
            {
                var command = new DeleteProjectCommand(id, user.UserId());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await DeleteProjectHandler.Handle(command, db, photos, logger, ct)).ToNoContentResult();
            })
            .WithName("DeleteProject")
            .WithTags("Projects")
            .WithSummary("Delete your project and its photos")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
