using System.Data;
using Colorlyb.Api.Common.Avatars;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Admin;

/// <summary>Users whose name or email contains <see cref="Q"/>, newest first; all of them when it is blank.</summary>
public sealed record SearchUsersQuery(string? Q, int Skip, int Take) : IQuery
{
    public override string ToString() => nameof(SearchUsersQuery); // the search text may be an email address
}

public sealed class SearchUsersValidator : AbstractValidator<SearchUsersQuery>
{
    public SearchUsersValidator()
    {
        RuleFor(query => query.Q).MaximumLength(100);
        RuleFor(query => query.Skip).GreaterThanOrEqualTo(0);
        RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
}

public static class UserDtos
{
    public const string Painter = "Painter";
    public const string Admin = "Admin";

    /// <summary>The role is null when Microsoft Graph is not configured: the app does not store it, Entra does.</summary>
    public static UserDto ToDto(this UserRow row, IAvatarStore avatars, IReadOnlySet<string>? adminIds) => new(
        row.Id, row.Username, row.Email,
        adminIds is null ? null : adminIds.Contains(row.Id) ? Admin : Painter,
        avatars.Url(row.AvatarPath, AvatarSizes.Small), avatars.Url(row.AvatarPath, AvatarSizes.Medium),
        row.IsDeleted, row.ErasedAt is not null, row.CreatedAt);
}

public static class SearchUsersHandler
{
    public static async Task<Result<IReadOnlyList<UserDto>>> Handle(
        SearchUsersQuery query, IDbConnection db, IAvatarStore avatars, IIdentityAdmin identity, ILogger<SearchUsersQuery> logger, CancellationToken ct)
    {
        var rows = await db.QueryAsync<UserRow>(new CommandDefinition(
            "sp_SearchUsers", new { Q = query.Q?.Trim(), query.Skip, query.Take },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        IReadOnlySet<string>? admins = null;
        if (identity.IsConfigured)
        {
            try
            {
                admins = await identity.GetAdminIdsAsync(ct);
            }
            catch (IdentityAdminException exception)
            {
                // The list is still useful without roles.
                logger.LogWarning(exception, "The roles could not be read from Microsoft Graph");
            }
        }

        return Result<IReadOnlyList<UserDto>>.Success([.. rows.Select(row => row.ToDto(avatars, admins))]);
    }
}

public sealed class SearchUsersEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/users", async (string? q, IValidator<SearchUsersQuery> validator, IDbConnection db, IAvatarStore avatars, IIdentityAdmin identity,
                ILogger<SearchUsersQuery> logger, CancellationToken ct, int skip = 0, int take = 20) =>
            {
                var query = new SearchUsersQuery(q, skip, take);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await SearchUsersHandler.Handle(query, db, avatars, identity, logger, ct)).ToHttpResult();
            })
            .WithName("SearchUsers")
            .WithTags("Admin")
            .WithSummary("Search users by name or email (Admin)")
            .Produces<IReadOnlyList<UserDto>>()
            .ProducesValidationProblem();
}
