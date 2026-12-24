using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.ProjectPhotos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>Profile photos kept in memory: what a test asserts is which photos exist, not Azure Blob Storage.</summary>
internal sealed class FakeAvatarStore : IAvatarStore
{
    public bool IsConfigured => true;

    /// <summary>The paths stored, by user.</summary>
    public Dictionary<string, List<string>> Photos { get; } = [];

    public List<string> Deleted { get; } = [];

    public Task<string> SaveAsync(string userId, AvatarVariants variants, CancellationToken ct)
    {
        var path = $"avatars/{userId}/{Guid.NewGuid():N}";
        if (!Photos.TryGetValue(userId, out var list))
            Photos[userId] = list = [];
        list.Add(path);
        return Task.FromResult(path);
    }

    public Task DeleteAsync(string userId, string? keepPath, CancellationToken ct)
    {
        if (Photos.TryGetValue(userId, out var list))
        {
            Deleted.AddRange(list.Where(path => path != keepPath));
            list.RemoveAll(path => path != keepPath);
        }
        return Task.CompletedTask;
    }

    public string? Url(string? avatarPath, string size) => avatarPath is null ? null : $"https://photos.test/{avatarPath}-{size}.webp";
}

/// <summary>Project photos kept in memory, by "{userId}/{projectId}/{name}".</summary>
internal sealed class FakeProjectPhotoStore : IProjectPhotoStore
{
    public bool IsConfigured => true;

    public Dictionary<string, ProjectPhotoVariants> Photos { get; } = [];

    public Task<string> SaveAsync(string userId, int projectId, ProjectPhotoVariants photo, CancellationToken ct)
    {
        var name = Guid.NewGuid().ToString("N");
        Photos[$"{userId}/{projectId}/{name}"] = photo;
        return Task.FromResult(name);
    }

    public Task<Stream?> OpenAsync(string userId, int projectId, string name, string size, CancellationToken ct) =>
        Task.FromResult<Stream?>(Photos.TryGetValue($"{userId}/{projectId}/{name}", out var photo)
            ? new MemoryStream(size == ProjectPhotoSizes.Small ? photo.Small : photo.Large)
            : null);

    public Task DeleteAsync(string userId, int? projectId, string? name, CancellationToken ct)
    {
        var prefix = projectId is null ? $"{userId}/" : $"{userId}/{projectId}/{name}";
        foreach (var key in Photos.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            Photos.Remove(key);
        return Task.CompletedTask;
    }
}

/// <summary>Microsoft Graph in memory: who is an Admin, and which accounts were deleted.</summary>
internal sealed class FakeIdentityAdmin : IIdentityAdmin
{
    public bool IsConfigured { get; set; } = true;

    public HashSet<string> Admins { get; } = [];

    public List<string> DeletedAccounts { get; } = [];

    /// <summary>When set, every call fails the way an unreachable Graph does.</summary>
    public bool Fail { get; set; }

    public Task<IReadOnlySet<string>> GetAdminIdsAsync(CancellationToken ct) =>
        Fail ? throw new IdentityAdminException("down") : Task.FromResult<IReadOnlySet<string>>(Admins.ToHashSet());

    public Task SetAdminAsync(string userId, bool admin, CancellationToken ct)
    {
        if (Fail)
            throw new IdentityAdminException("down");
        _ = admin ? Admins.Add(userId) : Admins.Remove(userId);
        return Task.CompletedTask;
    }

    public Task DeleteUserAsync(string userId, CancellationToken ct)
    {
        if (Fail)
            throw new IdentityAdminException("down");
        DeletedAccounts.Add(userId);
        return Task.CompletedTask;
    }
}

internal static class AccountFakes
{
    public static void Use(this IServiceCollection services, FakeAvatarStore? avatars, FakeIdentityAdmin? identity)
    {
        if (avatars is not null)
            services.Replace(ServiceDescriptor.Singleton<IAvatarStore>(avatars));
        if (identity is not null)
            services.Replace(ServiceDescriptor.Singleton<IIdentityAdmin>(identity));
    }
}
