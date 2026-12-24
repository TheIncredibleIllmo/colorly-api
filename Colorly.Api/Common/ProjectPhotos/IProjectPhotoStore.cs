namespace Colorly.Api.Common.ProjectPhotos;

/// <summary>
/// Where project photos are kept. They are personal: only their owner reads them, through the API. Blob Storage in the app; a
/// fake in tests.
/// </summary>
public interface IProjectPhotoStore
{
    bool IsConfigured { get; }

    /// <summary>Saves both sizes and returns the name to keep in ProjectPhotos.BlobName.</summary>
    Task<string> SaveAsync(string userId, int projectId, ProjectPhotoVariants photo, CancellationToken ct);

    /// <summary>One size ("sm" or "lg") as WebP; null when the picture is gone. The caller disposes the stream.</summary>
    Task<Stream?> OpenAsync(string userId, int projectId, string name, string size, CancellationToken ct);

    /// <summary>
    /// Deletes the photo <paramref name="name"/>, every photo of the project when that is null, or every photo of the user when
    /// both are.
    /// </summary>
    Task DeleteAsync(string userId, int? projectId, string? name, CancellationToken ct);
}

public static class ProjectPhotoSizes
{
    public const string Small = "sm";
    public const string Large = "lg";
}
