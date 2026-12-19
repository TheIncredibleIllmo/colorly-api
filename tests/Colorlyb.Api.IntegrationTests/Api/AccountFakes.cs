using Colorlyb.Api.Common.Avatars;
using Colorlyb.Api.Common.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Colorlyb.Api.IntegrationTests.Api;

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
