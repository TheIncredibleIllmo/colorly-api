using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Admin;

public sealed record StartCatalogImportCommand(string UserId, string FileName, IReadOnlyList<CatalogRow> Rows) : ICommand;

public sealed record CatalogImportStarted(int ImportId, int TotalRows);

public static class StartCatalogImportHandler
{
    public static async Task<Result<CatalogImportStarted>> Handle(
        StartCatalogImportCommand command, IDbConnection db, IMessageBus bus, CancellationToken ct)
    {
        var importId = await db.QuerySingleAsync<int>(new CommandDefinition(
            "sp_CreateCatalogImport",
            new { command.FileName, TotalRows = command.Rows.Count, command.UserId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        // Sent before the response goes out, so an accepted import is on the queue.
        foreach (var rows in CatalogCsv.Batches(command.Rows))
            await bus.PublishAsync(new ImportCatalogBatch(importId, rows));

        return Result<CatalogImportStarted>.Success(new(importId, command.Rows.Count));
    }
}

public sealed class StartCatalogImportEndpoint : IAdminEndpoint
{
    private const long MaxBytes = 5 * 1024 * 1024;

    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/paints/imports", async (IFormFile file, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            {
                if (file.Length > MaxBytes)
                    return Invalid("The file is larger than 5 MB.");

                await using var stream = file.OpenReadStream();
                var (rows, error) = CatalogCsv.Read(stream);
                if (error is not null)
                    return Invalid(error);

                var name = Path.GetFileName(file.FileName);
                var command = new StartCatalogImportCommand(user.UserId(), name[..Math.Min(name.Length, 260)], rows);
                return (await bus.InvokeAsync<Result<CatalogImportStarted>>(command, ct))
                    .ToHttpResult(StatusCodes.Status202Accepted);
            })
            .DisableAntiforgery() // the caller proves who they are with a bearer token, not a cookie
            .WithName("StartCatalogImport")
            .WithTags("Admin")
            .WithSummary("Import paints from a CSV file (Admin)")
            .Produces<CatalogImportStarted>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem();

    private static IResult Invalid(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [message] });
}
