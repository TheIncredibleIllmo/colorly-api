using System.Data;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Ocr;
using Colorlyb.Api.Common.RateLimiting;
using Colorlyb.Api.Common.Results;
using Colorlyb.Core;
using Dapper;
using System.Security.Claims;

namespace Colorlyb.Api.Features.Paints;

/// <summary>One photo of the code printed on a paint pot. It is read in memory and never stored.</summary>
public sealed record IdentifyPaintCommand(byte[] Image, string UserId) : ICommand
{
    public const int MaxBytes = 1_000_000;
    public const int MinSidePixels = 50;
    public const int MaxSidePixels = 10_000;

    public override string ToString() => nameof(IdentifyPaintCommand); // never the photo
}

public sealed record PaintIdentifyResponse(IReadOnlyList<string> RecognizedText, IReadOnlyList<PaintScanResultDto> Candidates);

public static class IdentifyPaintHandler
{
    // Properties, not a constructor, so the columns this does not use (slug, logo) need no place here.
    private sealed record BrandName
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }

    public static async Task<Result<PaintIdentifyResponse>> Handle(
        IdentifyPaintCommand command, IDbConnection db, ITextReader reader, CancellationToken ct)
    {
        var problem = Check(command.Image);
        if (problem is not null)
            return Result<PaintIdentifyResponse>.Failure(Error.Validation("Image", problem));

        IReadOnlyList<string> lines;
        try
        {
            lines = await reader.ReadLinesAsync(BinaryData.FromBytes(command.Image), ct);
        }
        catch (TextReaderUnavailableException)
        {
            return Result<PaintIdentifyResponse>.Failure(
                Error.Unavailable("Identify.Unavailable", "Reading a code from a photo is not available right now. Type the code instead."));
        }

        var brands = await db.QueryAsync<BrandName>(new CommandDefinition(
            "sp_ListBrands", new { ActiveOnly = false }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        // A brand named in the text ranks its own matches first (brand names are matched whole, without case).
        var text = string.Join(' ', lines);
        var preferred = brands.FirstOrDefault(brand => text.Contains(brand.Name, StringComparison.OrdinalIgnoreCase))?.Id;

        var candidates = await PaintsByBrandCode.FindAsync(
            db, BrandCodes.Candidates(lines), brandId: null, preferred, command.UserId, ct);
        return Result<PaintIdentifyResponse>.Success(new(lines, candidates));
    }

    private static string? Check(byte[] image)
    {
        if (image.Length == 0)
            return "The photo is empty.";
        if (image.Length > IdentifyPaintCommand.MaxBytes)
            return "The photo is larger than 1 MB.";
        if (ImageInfo.Read(image) is not { } info)
            return "The photo must be a JPEG or PNG.";
        if (Math.Min(info.Width, info.Height) < IdentifyPaintCommand.MinSidePixels
            || Math.Max(info.Width, info.Height) > IdentifyPaintCommand.MaxSidePixels)
            return $"The photo must be between {IdentifyPaintCommand.MinSidePixels} and {IdentifyPaintCommand.MaxSidePixels} pixels on each side.";
        return null;
    }
}

public sealed class IdentifyPaintEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/identify", async (IFormFile? image, ClaimsPrincipal user, IDbConnection db, ITextReader reader, CancellationToken ct) =>
            {
                if (image is null)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Image"] = ["Send one photo as the 'image' form field."] });

                // Refuse a big upload before reading it into memory.
                if (image.Length > IdentifyPaintCommand.MaxBytes)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Image"] = ["The photo is larger than 1 MB."] });

                await using var stream = image.OpenReadStream();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);

                return (await IdentifyPaintHandler.Handle(
                    new IdentifyPaintCommand(buffer.ToArray(), user.UserId()), db, reader, ct)).ToHttpResult();
            })
            .DisableAntiforgery() // a bearer-token API: there is no cookie to forge a request with
            .RequireRateLimiting(RateLimitSetup.IdentifyPaint)
            .WithName("IdentifyPaint")
            .WithTags("Paints")
            .WithSummary("Read the code printed on a paint pot from one photo")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<PaintIdentifyResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}
