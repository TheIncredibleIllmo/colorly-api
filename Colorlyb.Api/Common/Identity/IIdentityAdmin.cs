namespace Colorlyb.Api.Common.Identity;

/// <summary>
/// What the app asks of Entra External ID besides sign-in: who holds the Admin role, changing it, and deleting a login.
/// Done through Microsoft Graph; see docs/auth/authentication-strategy.md.
/// </summary>
public interface IIdentityAdmin
{
    bool IsConfigured { get; }

    /// <summary>The ids (oid) of everyone who holds the Admin app role.</summary>
    Task<IReadOnlySet<string>> GetAdminIdsAsync(CancellationToken ct);

    /// <summary>Gives or takes away the Admin app role. Doing it twice is fine.</summary>
    Task SetAdminAsync(string userId, bool admin, CancellationToken ct);

    /// <summary>Deletes the person's Entra account. An account that is already gone is fine.</summary>
    Task DeleteUserAsync(string userId, CancellationToken ct);
}

/// <summary>Microsoft Graph could not be reached or refused the call.</summary>
public sealed class IdentityAdminException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class UnconfiguredIdentityAdmin : IIdentityAdmin
{
    public bool IsConfigured => false;

    public Task<IReadOnlySet<string>> GetAdminIdsAsync(CancellationToken ct) => throw new InvalidOperationException("Microsoft Graph is not configured.");

    public Task SetAdminAsync(string userId, bool admin, CancellationToken ct) => throw new InvalidOperationException("Microsoft Graph is not configured.");

    public Task DeleteUserAsync(string userId, CancellationToken ct) => throw new InvalidOperationException("Microsoft Graph is not configured.");
}
