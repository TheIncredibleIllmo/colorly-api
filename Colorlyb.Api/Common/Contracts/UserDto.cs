namespace Colorlyb.Api.Common.Contracts;

/// <summary>A user as an Admin sees them. Email is personal data: this goes only to Admin routes.</summary>
public sealed record UserDto(
    string Id, string Username, string? Email, string? Role, string? AvatarUrlSmall, string? AvatarUrlMedium,
    bool IsDeleted, bool IsErased, DateTime CreatedAt);

/// <summary>A row of sp_SearchUsers or sp_GetUserById.</summary>
public sealed record UserRow
{
    public string Id { get; init; } = "";
    public string Username { get; init; } = "";
    public string? Email { get; init; }
    public string? AvatarPath { get; init; }
    public bool IsDeleted { get; init; }
    public DateTime? ErasedAt { get; init; }
    public DateTime CreatedAt { get; init; }
}
