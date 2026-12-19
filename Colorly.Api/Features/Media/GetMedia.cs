using Azure;
using Azure.Storage.Blobs;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;

namespace Colorly.Api.Features.Media;

/// <summary>A stored picture, opened for reading. The caller disposes the stream.</summary>
public sealed record MediaFile(Stream Content, string ContentType);

/// <summary>Reads the public pictures (profile photos and brand logos) from the storage account.</summary>
public interface IMediaReader
{
    Task<MediaFile?> OpenAsync(string container, string blob, CancellationToken ct);
}

public sealed class BlobMediaReader(BlobServiceClient service) : IMediaReader
{
    public async Task<MediaFile?> OpenAsync(string container, string blob, CancellationToken ct)
    {
        try
        {
            var result = await service.GetBlobContainerClient(container).GetBlobClient(blob).DownloadStreamingAsync(cancellationToken: ct);
            return new MediaFile(result.Value.Content, result.Value.Details.ContentType);
        }
        catch (RequestFailedException failure) when (failure.Status == StatusCodes.Status404NotFound)
        {
            return null;
        }
    }
}

public sealed class UnconfiguredMediaReader : IMediaReader
{
    public Task<MediaFile?> OpenAsync(string container, string blob, CancellationToken ct) => Task.FromResult<MediaFile?>(null);
}

public static class MediaSetup
{
    public static void AddMediaReader(this IServiceCollection services, BlobServiceClient? blobs)
    {
        if (blobs is not null)
            services.AddSingleton<IMediaReader>(new BlobMediaReader(blobs));
        else
            services.AddSingleton<IMediaReader, UnconfiguredMediaReader>();
    }
}

/// <summary>Only the two public containers can be read, and only by a plain name: no path climbing, no other container.</summary>
public static class MediaPaths
{
    public const int MaxBlobLength = 200;
    private static readonly string[] Containers = ["avatars", "brand-logos"];

    public static bool IsAllowed(string container, string blob) =>
        Containers.Contains(container, StringComparer.Ordinal)
        && blob.Length is > 0 and <= MaxBlobLength
        && !blob.StartsWith('/')
        && !blob.Contains('\\')
        && !blob.Split('/').Any(part => part is "" or "." or "..");
}

public sealed record GetMediaQuery(string Container, string Blob) : IQuery;

public static class GetMediaHandler
{
    public static async Task<Result<MediaFile>> Handle(GetMediaQuery query, IMediaReader reader, CancellationToken ct)
    {
        var notFound = Result<MediaFile>.Failure(Error.NotFound("Media.NotFound", "There is no such picture."));
        if (!MediaPaths.IsAllowed(query.Container, query.Blob))
            return notFound;

        return await reader.OpenAsync(query.Container, query.Blob, ct) is { } file ? Result<MediaFile>.Success(file) : notFound;
    }
}

/// <summary>
/// GET /media/{container}/{blob}, anonymous. In production the pictures are loaded straight from their public storage
/// address. The local storage emulator's address only exists on the developer's computer, so the web app reads those
/// through this route, which is what lets a phone see a logo or a profile photo.
/// </summary>
public sealed class GetMediaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/media/{container}/{**blob}", async (string container, string blob, HttpContext http, IMediaReader reader, CancellationToken ct) =>
            {
                var result = await GetMediaHandler.Handle(new GetMediaQuery(container, blob), reader, ct);
                if (!result.IsSuccess)
                    return result.ToHttpResult();

                http.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; // a new upload has a new name
                return Results.Stream(result.Value!.Content, result.Value.ContentType);
            })
            .WithName("GetMedia")
            .WithTags("Media")
            .WithSummary("Read a profile photo or a brand logo")
            .Produces(StatusCodes.Status200OK, contentType: "image/webp")
            .ProducesProblem(StatusCodes.Status404NotFound);
}
