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

public sealed record DeleteProjectPhotoCommand(int ProjectId, int PhotoId, string UserId) : ICommand;

public sealed class DeleteProjectPhotoValidator : AbstractValidator<DeleteProjectPhotoCommand>
{
    public DeleteProjectPhotoValidator()
    {
        RuleFor(command => command.ProjectId).GreaterThan(0).OverridePropertyName("id");
        RuleFor(command => command.PhotoId).GreaterThan(0).OverridePropertyName("photoId");
    }
}

public static class DeleteProjectPhotoHandler
{
    public static async Task<Result<Unit>> Handle(
        DeleteProjectPhotoCommand command, IDbConnection db, IProjectPhotoStore store, ILogger<DeleteProjectPhotoCommand> logger, CancellationToken ct)
    {
        var name = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "sp_DeleteProjectPhoto", new { command.PhotoId, command.ProjectId, command.UserId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (name is null)
            return Result<Unit>.Failure(ProjectData.PhotoNotFound);

        await ProjectData.DeletePicturesAsync(store, command.UserId, command.ProjectId, name, logger, ct);
        return Result<Unit>.Success(default);
    }
}

public sealed class DeleteProjectPhotoEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/projects/{id:int}/photos/{photoId:int}", async (int id, int photoId, ClaimsPrincipal user, IValidator<DeleteProjectPhotoCommand> validator,
                IDbConnection db, IProjectPhotoStore store, ILogger<DeleteProjectPhotoCommand> logger, CancellationToken ct) =>
            {
                var command = new DeleteProjectPhotoCommand(id, photoId, user.UserId());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await DeleteProjectPhotoHandler.Handle(command, db, store, logger, ct)).ToNoContentResult();
            })
            .WithName("DeleteProjectPhoto")
            .WithTags("Projects")
            .WithSummary("Delete a photo of your project, with the colors picked on it")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
