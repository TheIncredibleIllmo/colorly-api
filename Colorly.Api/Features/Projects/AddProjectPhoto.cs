using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

/// <summary>A photo for one of the caller's projects, as the bytes of a JPEG, PNG or WebP file.</summary>
public sealed record AddProjectPhotoCommand(int ProjectId, string UserId, byte[] Image) : ICommand
{
    public override string ToString() => nameof(AddProjectPhotoCommand); // never the photo
}

public sealed class AddProjectPhotoValidator : AbstractValidator<AddProjectPhotoCommand>
{
    public const string SizeMessage = "The photo must be between 1 KB and 8 MB.";

    public AddProjectPhotoValidator()
    {
        RuleFor(command => command.ProjectId).GreaterThan(0).OverridePropertyName("id");
        RuleFor(command => command.Image.Length)
            .InclusiveBetween(ProjectPhotoImages.MinBytes, ProjectPhotoImages.MaxBytes)
            .OverridePropertyName("Photo")
            .WithMessage(SizeMessage);
        RuleFor(command => command.Image)
            .Must(image => AvatarImages.IsAllowedType(image))
            .OverridePropertyName("Photo")
            .WithMessage("The photo must be a JPEG, PNG or WebP image.");
    }
}

public static class AddProjectPhotoHandler
{
    /// <summary>What sp_AddProjectPhoto answers in @Outcome.</summary>
    private enum Outcome { Added = 0, NotFound = 1, LimitReached = 2 }

    public static async Task<Result<ProjectDto>> Handle(AddProjectPhotoCommand command, IDbConnection db, IProjectPhotoStore store, CancellationToken ct)
    {
        if (!store.IsConfigured)
            return Result<ProjectDto>.Failure(Error.Unavailable("Photo.Unavailable", "Project photos are not available right now."));

        var processed = ProjectPhotoImages.Process(command.Image);
        if (!processed.IsSuccess)
            return Result<ProjectDto>.Failure(processed.Error!.Value);

        // The picture first: a row without its picture would show a broken photo.
        var photo = processed.Value!;
        var name = await store.SaveAsync(command.UserId, command.ProjectId, photo, ct);

        var parameters = new DynamicParameters(new
        {
            command.ProjectId,
            command.UserId,
            BlobName = name,
            photo.Width,
            photo.Height,
            MaxRows = PersonalLimits.ProjectPhotos
        });
        parameters.Add("PhotoId", dbType: DbType.Int32, direction: ParameterDirection.Output);
        parameters.Add("Outcome", dbType: DbType.Int32, direction: ParameterDirection.Output);

        var outcome = (Outcome?)null;
        try
        {
            await db.ExecuteAsync(new CommandDefinition(
                "sp_AddProjectPhoto", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));
            outcome = (Outcome)parameters.Get<int>("Outcome");
        }
        finally
        {
            if (outcome != Outcome.Added)
                await store.DeleteAsync(command.UserId, command.ProjectId, name, CancellationToken.None);
        }

        return outcome switch
        {
            Outcome.NotFound => Result<ProjectDto>.Failure(ProjectData.NotFound),
            Outcome.LimitReached => Result<ProjectDto>.Failure(PersonalLimits.Reached("ProjectPhotos", PersonalLimits.ProjectPhotos)),
            _ => Result<ProjectDto>.Success((await ProjectData.GetAsync(db, command.ProjectId, command.UserId, ct))!)
        };
    }
}

public sealed class AddProjectPhotoEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/projects/{id:int}/photos", async (int id, IFormFile? file, ClaimsPrincipal user, IValidator<AddProjectPhotoCommand> validator,
                IDbConnection db, IProjectPhotoStore store, CancellationToken ct) =>
            {
                if (file is null)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Photo"] = ["Send one photo as the 'file' form field."] });

                // Refuse a big upload before reading it into memory.
                if (file.Length > ProjectPhotoImages.MaxBytes)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Photo"] = [AddProjectPhotoValidator.SizeMessage] });

                await using var stream = file.OpenReadStream();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);

                var command = new AddProjectPhotoCommand(id, user.UserId(), buffer.ToArray());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await AddProjectPhotoHandler.Handle(command, db, store, ct)).ToHttpResult(StatusCodes.Status201Created);
            })
            .DisableAntiforgery() // a bearer-token API: there is no cookie to forge a request with
            .RequireRateLimiting(RateLimitSetup.ProjectPhoto)
            .WithName("AddProjectPhoto")
            .WithTags("Projects")
            .WithSummary("Add a photo to your project (JPEG, PNG or WebP, 1 KB to 8 MB); answers the project")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<ProjectDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}
