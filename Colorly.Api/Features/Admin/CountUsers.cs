using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Admin;

/// <summary>How many users <see cref="SearchUsersQuery"/> finds for the same text, so the list can say "Page 1 of N".</summary>
public sealed record CountUsersQuery(string? Q) : IQuery
{
    public override string ToString() => nameof(CountUsersQuery); // the search text may be an email address
}

public sealed record UserCountDto(int Total);

public sealed class CountUsersValidator : AbstractValidator<CountUsersQuery>
{
    public CountUsersValidator() => RuleFor(query => query.Q).MaximumLength(100);
}

public static class CountUsersHandler
{
    public static async Task<Result<UserCountDto>> Handle(CountUsersQuery query, IDbConnection db, CancellationToken ct)
    {
        var total = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "sp_CountUsers", new { Q = query.Q?.Trim() }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return Result<UserCountDto>.Success(new UserCountDto(total));
    }
}

public sealed class CountUsersEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/admin/users/count", async (string? q, IValidator<CountUsersQuery> validator, IDbConnection db, CancellationToken ct) =>
            {
                var query = new CountUsersQuery(q);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await CountUsersHandler.Handle(query, db, ct)).ToHttpResult();
            })
            .WithName("CountUsers")
            .WithTags("Admin")
            .WithSummary("How many users match a name or email search, for \"Page 1 of N\" (Admin)")
            .Produces<UserCountDto>()
            .ProducesValidationProblem();
}
