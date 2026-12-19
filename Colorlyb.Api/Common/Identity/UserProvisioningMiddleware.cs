using System.Data;
using Dapper;

namespace Colorlyb.Api.Common.Identity;

/// <summary>
/// Creates the Users row on a user's first request and rejects suspended or erased users. The result is not
/// cached, so a suspension applies to the next request; see docs/auth/authentication-strategy.md.
/// </summary>
public sealed class UserProvisioningMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IDbConnection db)
    {
        var user = context.User;
        if (user.IsSignedInUser())
        {
            var blocked = await db.QuerySingleAsync<bool>(new CommandDefinition(
                "sp_UpsertUser",
                new
                {
                    UserId = user.UserId(),
                    Email = user.FindFirst(Claims.Email)?.Value,
                    DisplayName = user.FindFirst(Claims.Name)?.Value,
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: context.RequestAborted));

            if (blocked)
            {
                await TypedResults.Problem("This account is blocked.", statusCode: StatusCodes.Status403Forbidden)
                    .ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }
}
