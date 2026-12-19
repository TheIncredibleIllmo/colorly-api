using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Avatars;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.RateLimiting;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Users;

/// <summary>The caller's new profile photo, as the bytes of a JPEG, PNG or WebP file.</summary>
public sealed record UploadProfilePhotoCommand(string UserId, byte[] Image) : ICommand
{
    public override string ToString() => nameof(UploadProfilePhotoCommand); // never the photo
}

public sealed record AvatarUrlsDto(string? AvatarUrlSmall, string? AvatarUrlMedium);

public sealed class UploadProfilePhotoValidator : AbstractValidator<UploadProfilePhotoCommand>
{
    public UploadProfilePhotoValidator()
    {
        RuleFor(command => command.Image.Length)
            .InclusiveBetween(AvatarImages.MinBytes, AvatarImages.MaxBytes)
            .WithName("Photo")
            .WithMessage("The photo must be between 1 KB and 5 MB.");
        RuleFor(command => command.Image)
            .Must(image => AvatarImages.IsAllowedType(image))
            .WithName("Photo")
            .WithMessage("The photo must be a JPEG, PNG or WebP image.");
    }
}

public static class UploadProfilePhotoHandler
{
    public static async Task<Result<AvatarUrlsDto>> Handle(UploadProfilePhotoCommand command, IDbConnection db, IAvatarStore store, CancellationToken ct)
    {
        if (!store.IsConfigured)
            return Result<AvatarUrlsDto>.Failure(Error.Unavailable("Avatar.Unavailable", "Profile photos are not available right now."));

        var processed = AvatarImages.Process(command.Image);
        if (!processed.IsSuccess)
            return Result<AvatarUrlsDto>.Failure(processed.Error!.Value);

        var path = await store.SaveAsync(command.UserId, processed.Value!, ct);
        await db.ExecuteAsync(new CommandDefinition(
            "sp_UpdateUserAvatar", new { command.UserId, AvatarPath = path },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        // The previous photo is replaced, not kept.
        await store.DeleteAsync(command.UserId, keepPath: path, ct);

        return Result<AvatarUrlsDto>.Success(new(store.Url(path, AvatarSizes.Small), store.Url(path, AvatarSizes.Medium)));
    }
}

public sealed class UploadProfilePhotoEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/users/me/avatar", async (IFormFile? file, ClaimsPrincipal user, IValidator<UploadProfilePhotoCommand> validator, IDbConnection db,
                IAvatarStore store, CancellationToken ct) =>
            {
                if (file is null)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Photo"] = ["Send one photo as the 'file' form field."] });

                // Refuse a big upload before reading it into memory.
                if (file.Length > AvatarImages.MaxBytes)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Photo"] = ["The photo must be between 1 KB and 5 MB."] });

                await using var stream = file.OpenReadStream();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);

                var command = new UploadProfilePhotoCommand(user.UserId(), buffer.ToArray());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UploadProfilePhotoHandler.Handle(command, db, store, ct)).ToHttpResult();
            })
            .DisableAntiforgery() // a bearer-token API: there is no cookie to forge a request with
            .RequireRateLimiting(RateLimitSetup.AvatarUpload)
            .WithName("UploadProfilePhoto")
            .WithTags("Users")
            .WithSummary("Upload your profile photo (JPEG, PNG or WebP, 1 KB to 5 MB, at least 200x200)")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<AvatarUrlsDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}
