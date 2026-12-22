using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;

namespace Colorly.Api.Features.Admin;

/// <summary>Purges end-to-end browser test data (sp_PurgeE2EData). Development with E2E:SigningKey only.</summary>
public sealed record PurgeE2EDataCommand : ICommand;

public sealed record PurgeE2EDataResult(int Users, int Brands, int Paints, int Imports, int Recipes);

public static class PurgeE2EDataHandler
{
    public static async Task<Result<PurgeE2EDataResult>> Handle(
        PurgeE2EDataCommand command, IDbConnection db, ICatalogCache cache, ILogger<PurgeE2EDataCommand> logger, CancellationToken ct)
    {
        var result = await db.QuerySingleAsync<PurgeE2EDataResult>(new CommandDefinition(
            "sp_PurgeE2EData", commandType: CommandType.StoredProcedure, cancellationToken: ct));

        await cache.InvalidateAsync(ct);
        logger.LogInformation(
            "Purged E2E test data: {Users} users, {Brands} brands, {Paints} paints, {Imports} imports, {Recipes} recipes",
            result.Users, result.Brands, result.Paints, result.Imports, result.Recipes);

        return Result<PurgeE2EDataResult>.Success(result);
    }
}

public sealed class PurgeE2EDataEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/e2e/purge", async (
                IHostEnvironment environment, IConfiguration configuration, IDbConnection db,
                ICatalogCache cache, ILogger<PurgeE2EDataCommand> logger, CancellationToken ct) =>
            {
                if (!environment.IsDevelopment() || string.IsNullOrEmpty(configuration[AuthSetup.E2EKeySetting]))
                    return Results.NotFound();

                return (await PurgeE2EDataHandler.Handle(new PurgeE2EDataCommand(), db, cache, logger, ct)).ToHttpResult();
            })
            .WithName("PurgeE2EData")
            .WithTags("Admin")
            .WithSummary("Remove end-to-end test data (Admin, Development with E2E signing key only)")
            .Produces<PurgeE2EDataResult>()
            .Produces(StatusCodes.Status404NotFound);
}
