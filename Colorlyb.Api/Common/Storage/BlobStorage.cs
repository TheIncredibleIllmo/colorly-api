using Azure.Identity;
using Azure.Storage.Blobs;

namespace Colorlyb.Api.Common.Storage;

/// <summary>
/// The storage account for public images: profile photos and brand logos, each in its own container. See
/// docs/architecture/user-avatar-storage.md.
/// </summary>
public static class BlobStorage
{
    public const string ConnectionName = "avatars";
    public const string ServiceUriSetting = "Avatars:ServiceUri";

    /// <summary>
    /// From the connection string "avatars" (the AppHost gives the storage emulator's), or Avatars:ServiceUri with the
    /// app's managed identity. Null with neither: uploads then answer 503 and the rest of the API works.
    /// </summary>
    public static BlobServiceClient? CreateClient(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionName) is { Length: > 0 } connectionString
            ? new BlobServiceClient(connectionString)
            : configuration[ServiceUriSetting] is { Length: > 0 } serviceUri
                ? new BlobServiceClient(new Uri(serviceUri), new DefaultAzureCredential())
                : null;
}
