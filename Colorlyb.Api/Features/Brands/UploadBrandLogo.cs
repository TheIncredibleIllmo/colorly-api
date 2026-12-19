using System.Data;
using Colorlyb.Api.Common.Avatars;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Brands;

/// <summary>A new logo for a brand, as the bytes of a PNG, JPEG or WebP file.</summary>
public sealed record UploadBrandLogoCommand(int BrandId, byte[] Image) : ICommand
{
    public override string ToString() => nameof(UploadBrandLogoCommand); // never the image
}

public sealed class UploadBrandLogoValidator : AbstractValidator<UploadBrandLogoCommand>
{
    public UploadBrandLogoValidator()
    {
        RuleFor(command => command.BrandId).GreaterThan(0).OverridePropertyName("id");
        RuleFor(command => command.Image.Length)
            .InclusiveBetween(BrandLogoImages.MinBytes, BrandLogoImages.MaxBytes)
            .OverridePropertyName("Logo")
            .WithMessage("The logo must be between 100 bytes and 1 MB.");
        RuleFor(command => command.Image)
            .Must(image => AvatarImages.IsAllowedType(image)) // the same file-signature check as profile photos
            .OverridePropertyName("Logo")
            .WithMessage("The logo must be a PNG, JPEG or WebP image.");
    }
}

public static class UploadBrandLogoHandler
{
    public static async Task<Result<BrandAdminDto>> Handle(
        UploadBrandLogoCommand command, IDbConnection db, IBrandLogoStore store, ICatalogCache cache, CancellationToken ct)
    {
        if (!store.IsConfigured)
            return Result<BrandAdminDto>.Failure(Error.Unavailable("Logo.Unavailable", "Logo uploads are not available right now."));
        if (await BrandWrites.GetAsync(db, command.BrandId, ct) is null)
            return Result<BrandAdminDto>.Failure(BrandWrites.NotFound);

        var processed = BrandLogoImages.Process(command.Image);
        if (!processed.IsSuccess)
            return Result<BrandAdminDto>.Failure(processed.Error!.Value);

        var url = await store.SaveAsync(command.BrandId, processed.Value!, ct);
        await db.ExecuteAsync(new CommandDefinition(
            "sp_SetBrandLogo", new { command.BrandId, LogoUrl = url }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        await store.DeleteOthersAsync(command.BrandId, url, ct); // the previous logo is replaced, not kept
        await cache.InvalidateAsync(ct);

        return Result<BrandAdminDto>.Success((await BrandWrites.GetAsync(db, command.BrandId, ct))!);
    }
}

public sealed class UploadBrandLogoEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/admin/brands/{id:int}/logo", async (int id, IFormFile? file, IValidator<UploadBrandLogoCommand> validator,
                IDbConnection db, IBrandLogoStore store, ICatalogCache cache, CancellationToken ct) =>
            {
                if (file is null)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Logo"] = ["Send one image as the 'file' form field."] });

                // Refuse a big upload before reading it into memory.
                if (file.Length > BrandLogoImages.MaxBytes)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Logo"] = ["The logo must be between 100 bytes and 1 MB."] });

                await using var stream = file.OpenReadStream();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);

                var command = new UploadBrandLogoCommand(id, buffer.ToArray());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UploadBrandLogoHandler.Handle(command, db, store, cache, ct)).ToHttpResult();
            })
            .DisableAntiforgery() // a bearer-token API: there is no cookie to forge a request with
            .WithName("UploadBrandLogo")
            .WithTags("Admin")
            .WithSummary("Upload a brand's logo; it replaces the current one (Admin)")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<BrandAdminDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}
