using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Colorly.Api.Common.ProjectPhotos;

/// <summary>
/// Project photos in the "project-photos" container, which GET /media does not serve. Blobs:
/// {userId}/{projectId}/{name}-sm.webp and -lg.webp.
/// </summary>
public sealed class BlobProjectPhotoStore(BlobServiceClient service) : IProjectPhotoStore
{
    public const string Container = "project-photos";

    private readonly BlobContainerClient _container = service.GetBlobContainerClient(Container);
    private volatile bool _containerExists;

    public bool IsConfigured => true;

    public async Task<string> SaveAsync(string userId, int projectId, ProjectPhotoVariants photo, CancellationToken ct)
    {
        if (!_containerExists)
        {
            await _container.CreateIfNotExistsAsync(cancellationToken: ct); // private; harmless when two requests do it at once
            _containerExists = true;
        }

        var name = Guid.NewGuid().ToString("N");
        var options = new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = "image/webp" } };
        await Task.WhenAll(
            Blob(userId, projectId, name, ProjectPhotoSizes.Small).UploadAsync(new BinaryData(photo.Small), options, ct),
            Blob(userId, projectId, name, ProjectPhotoSizes.Large).UploadAsync(new BinaryData(photo.Large), options, ct));
        return name;
    }

    public async Task<Stream?> OpenAsync(string userId, int projectId, string name, string size, CancellationToken ct)
    {
        try
        {
            var result = await Blob(userId, projectId, name, size).DownloadStreamingAsync(cancellationToken: ct);
            return result.Value.Content;
        }
        catch (RequestFailedException failure) when (failure.Status == StatusCodes.Status404NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string userId, int? projectId, string? name, CancellationToken ct)
    {
        var prefix = projectId is null ? $"{userId}/" : name is null ? $"{userId}/{projectId}/" : $"{userId}/{projectId}/{name}-";
        try
        {
            await foreach (var blob in _container.GetBlobsAsync(BlobTraits.None, BlobStates.None, prefix, ct))
                await _container.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: ct);
        }
        catch (RequestFailedException failure) when (failure.Status == StatusCodes.Status404NotFound)
        {
            // No container yet: nobody has added a photo.
        }
    }

    private BlobClient Blob(string userId, int projectId, string name, string size) =>
        _container.GetBlobClient($"{userId}/{projectId}/{name}-{size}.webp");
}

/// <summary>No storage account is set up: photos cannot be added.</summary>
public sealed class UnconfiguredProjectPhotoStore : IProjectPhotoStore
{
    public bool IsConfigured => false;

    public Task<string> SaveAsync(string userId, int projectId, ProjectPhotoVariants photo, CancellationToken ct) =>
        throw new InvalidOperationException("Project photos are not configured.");

    public Task<Stream?> OpenAsync(string userId, int projectId, string name, string size, CancellationToken ct) => Task.FromResult<Stream?>(null);

    public Task DeleteAsync(string userId, int? projectId, string? name, CancellationToken ct) => Task.CompletedTask;
}

public static class ProjectPhotoSetup
{
    /// <summary>Blob Storage when there is a storage account (see <see cref="Storage.BlobStorage"/>); otherwise uploads answer 503.</summary>
    public static void AddProjectPhotoStore(this IServiceCollection services, BlobServiceClient? blobs)
    {
        if (blobs is not null)
            services.AddSingleton<IProjectPhotoStore>(new BlobProjectPhotoStore(blobs));
        else
            services.AddSingleton<IProjectPhotoStore, UnconfiguredProjectPhotoStore>();
    }
}
