using System.Data;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Admin;

public sealed record StartCatalogImportCommand(string FileName, IReadOnlyList<CatalogRow> Rows) : ICommand;

public sealed record CatalogImportStarted(int ImportId, int TotalRows);

public static class StartCatalogImportHandler
{
    // Stands in for the signed-in Admin until authentication exists. The endpoint is Development only.
    public const string LocalAdminId = "local-dev-admin";

    public static async Task<Result<CatalogImportStarted>> Handle(
        StartCatalogImportCommand command, IDbConnection db, IMessageBus bus, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition(
            "sp_UpsertUser", new { UserId = LocalAdminId, Email = (string?)null, DisplayName = "Local development admin" },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var importId = await db.QuerySingleAsync<int>(new CommandDefinition(
            "sp_CreateCatalogImport",
            new { command.FileName, TotalRows = command.Rows.Count, UserId = LocalAdminId },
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
        app.MapPost("/admin/paints/imports", async (IFormFile file, HttpRequest request, IMessageBus bus, CancellationToken ct) =>
            {
                // A file upload needs no CORS preflight, so without sign-in any web page could post one here.
                if (request.Headers["Sec-Fetch-Site"] == "cross-site")
                    return TypedResults.Problem("Cross-site uploads are not allowed.", statusCode: StatusCodes.Status403Forbidden);

                if (file.Length > MaxBytes)
                    return Invalid("The file is larger than 5 MB.");

                await using var stream = file.OpenReadStream();
                var (rows, error) = CatalogCsv.Read(stream);
                if (error is not null)
                    return Invalid(error);

                var name = Path.GetFileName(file.FileName);
                var command = new StartCatalogImportCommand(name[..Math.Min(name.Length, 260)], rows);
                return (await bus.InvokeAsync<Result<CatalogImportStarted>>(command, ct))
                    .ToHttpResult(StatusCodes.Status202Accepted);
            })
            .DisableAntiforgery() // no cookies to protect; see the cross-site check above
            .WithName("StartCatalogImport")
            .WithTags("Admin")
            .WithSummary("Import paints from a CSV file (Admin)")
            .Produces<CatalogImportStarted>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);

    private static IResult Invalid(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [message] });
}
