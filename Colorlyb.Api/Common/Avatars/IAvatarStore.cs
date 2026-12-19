namespace Colorlyb.Api.Common.Avatars;

/// <summary>Where profile photos are kept. Blob Storage in the app; a fake in tests.</summary>
public interface IAvatarStore
{
    bool IsConfigured { get; }

    /// <summary>Saves both sizes under a new name. Returns the path stored in Users.AvatarPath: avatars/{userId}/{uploadId}.</summary>
    Task<string> SaveAsync(string userId, AvatarVariants variants, CancellationToken ct);

    /// <summary>Deletes every photo of the user, except the one at <paramref name="keepPath"/>.</summary>
    Task DeleteAsync(string userId, string? keepPath, CancellationToken ct);

    /// <summary>The address of one size ("sm" or "md") of a stored photo; null when there is none.</summary>
    string? Url(string? avatarPath, string size);
}

public static class AvatarSizes
{
    public const string Small = "sm";
    public const string Medium = "md";
}
