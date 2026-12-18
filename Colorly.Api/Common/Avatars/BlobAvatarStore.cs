using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Colorly.Api.Common.Avatars;

/// <summary>
/// Profile photos in the "avatars" container of a storage account, public to read by their address (the name has a random
/// part, and an avatar is not sensitive). Blobs: {userId}/{uploadId}-sm.webp and -md.webp.
/// </summary>
public sealed class BlobAvatarStore(BlobServiceClient service) : IAvatarStore
{
    public const string Container = "avatars";

    private readonly SemaphoreSlim _ready = new(1, 1);
    private bool _containerExists;

    public bool IsConfigured => true;

    public async Task<string> SaveAsync(string userId, AvatarVariants variants, CancellationToken ct)
    {
        var container = await EnsureContainerAsync(ct);
        var uploadId = Guid.NewGuid().ToString("N");

        foreach (var (size, bytes) in new[] { (AvatarSizes.Small, variants.Small), (AvatarSizes.Medium, variants.Medium) })
        {
            var options = new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = "image/webp", CacheControl = "public, max-age=31536000, immutable" }
            };
            await container.GetBlobClient($"{userId}/{uploadId}-{size}.webp").UploadAsync(new BinaryData(bytes), options, ct);
        }

        return $"{Container}/{userId}/{uploadId}";
    }

    public async Task DeleteAsync(string userId, string? keepPath, CancellationToken ct)
    {
        var container = service.GetBlobContainerClient(Container);
        var keep = keepPath is null ? null : keepPath[(Container.Length + 1)..] + "-"; // "{userId}/{uploadId}-"

        await foreach (var blob in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, $"{userId}/", ct))
        {
            if (keep is null || !blob.Name.StartsWith(keep, StringComparison.Ordinal))
                await container.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: ct);
        }
    }

    public string? Url(string? avatarPath, string size) =>
        string.IsNullOrEmpty(avatarPath) ? null : $"{service.Uri.AbsoluteUri.TrimEnd('/')}/{avatarPath}-{size}.webp";

    private async Task<BlobContainerClient> EnsureContainerAsync(CancellationToken ct)
    {
        var container = service.GetBlobContainerClient(Container);
        if (_containerExists)
            return container;

        await _ready.WaitAsync(ct);
        try
        {
            if (!_containerExists)
            {
                await container.CreateIfNotExistsAsync(PublicAccessType.Blob, cancellationToken: ct);
                _containerExists = true;
            }
        }
        finally
        {
            _ready.Release();
        }
        return container;
    }
}

/// <summary>No storage account is set up: photos cannot be saved and no address is built.</summary>
public sealed class UnconfiguredAvatarStore : IAvatarStore
{
    public bool IsConfigured => false;

    public Task<string> SaveAsync(string userId, AvatarVariants variants, CancellationToken ct) =>
        throw new InvalidOperationException("Profile photos are not configured.");

    public Task DeleteAsync(string userId, string? keepPath, CancellationToken ct) => Task.CompletedTask;

    public string? Url(string? avatarPath, string size) => null;
}

public static class AvatarSetup
{
    public const string ConnectionName = "avatars";
    public const string ServiceUriSetting = "Avatars:ServiceUri";

    /// <summary>
    /// The connection string "avatars" (the AppHost gives the storage emulator's), or Avatars:ServiceUri with the app's
    /// managed identity. With neither, uploading answers 503 and the rest of the API works.
    /// </summary>
    public static void AddAvatarStore(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration.GetConnectionString(ConnectionName) is { Length: > 0 } connectionString)
            services.AddSingleton<IAvatarStore>(new BlobAvatarStore(new BlobServiceClient(connectionString)));
        else if (configuration[ServiceUriSetting] is { Length: > 0 } serviceUri)
            services.AddSingleton<IAvatarStore>(new BlobAvatarStore(new BlobServiceClient(new Uri(serviceUri), new DefaultAzureCredential())));
        else
            services.AddSingleton<IAvatarStore, UnconfiguredAvatarStore>();
    }
}
