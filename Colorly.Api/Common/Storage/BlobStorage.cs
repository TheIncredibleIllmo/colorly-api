using Azure.Identity;
using Azure.Storage.Blobs;

namespace Colorly.Api.Common.Storage;

/// <summary>
/// The storage account for pictures: profile photos, brand logos and project photos, each in its own container. See
/// docs/architecture/user-avatar-storage.md.
/// </summary>
public static class BlobStorage
{
    public const string ConnectionName = "avatars";
    public const string ServiceUriSetting = "Avatars:ServiceUri";

    /// <summary>True when the setting is a key/SAS connection string (e.g. Azurite), false when it is a blob endpoint URL.</summary>
    public static bool IsConnectionString(string value) => value.Contains('=');

    /// <summary>
    /// From the connection string "avatars" (the AppHost gives the storage emulator's, and Azure gives the blob endpoint
    /// URL for Managed Identity), or Avatars:ServiceUri with Managed Identity. Null with neither: uploads then answer 503
    /// and the rest of the API works.
    /// </summary>
    public static BlobServiceClient? CreateClient(IConfiguration configuration)
    {
        if (configuration.GetConnectionString(ConnectionName) is { Length: > 0 } connection)
            return IsConnectionString(connection)
                ? new BlobServiceClient(connection)
                : new BlobServiceClient(new Uri(connection), new DefaultAzureCredential());

        return configuration[ServiceUriSetting] is { Length: > 0 } serviceUri
            ? new BlobServiceClient(new Uri(serviceUri), new DefaultAzureCredential())
            : null;
    }
}
