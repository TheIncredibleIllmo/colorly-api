using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Avatars;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;

namespace Colorlyb.Api.Features.Users;

public sealed record GetMeQuery(string UserId) : IQuery;

public sealed record MeDto(string Id, string Username, string PreferredLocale, string? AvatarUrlSmall, string? AvatarUrlMedium);

public static class GetMeHandler
{
    private sealed record Row(string Id, string Username, string PreferredLocale, string? AvatarPath);

    public static async Task<Result<MeDto>> Handle(GetMeQuery query, IDbConnection db, IAvatarStore avatars, CancellationToken ct)
    {
        var row = await db.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            "sp_GetMe", new { query.UserId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return row is null
            ? Result<MeDto>.Failure(Error.NotFound("User.NotFound", "The user does not exist."))
            : Result<MeDto>.Success(new(row.Id, row.Username, row.PreferredLocale,
                avatars.Url(row.AvatarPath, AvatarSizes.Small), avatars.Url(row.AvatarPath, AvatarSizes.Medium)));
    }
}

public sealed class GetMeEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/users/me", async (ClaimsPrincipal user, IDbConnection db, IAvatarStore avatars, CancellationToken ct) =>
                (await GetMeHandler.Handle(new GetMeQuery(user.UserId()), db, avatars, ct)).ToHttpResult())
            .WithName("GetMe")
            .WithTags("Users")
            .WithSummary("Your own profile: name, language and photo")
            .Produces<MeDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
