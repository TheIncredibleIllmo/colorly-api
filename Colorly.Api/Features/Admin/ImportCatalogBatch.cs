using System.Data;
using System.Globalization;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Wolverine;
using Dapper;
using Microsoft.Data.SqlClient;
using Wolverine;

namespace Colorly.Api.Features.Admin;

/// <summary>Queued rows of one import. Runs on an in-process queue until messaging exists.</summary>
public sealed record ImportCatalogBatch(int ImportId, CatalogRow[] Rows) : ICommand;

public sealed record CatalogPaint : PaintFields;

public sealed class CatalogPaintValidator(TimeProvider time) : PaintFieldsValidator<CatalogPaint>(time);

public static class ImportCatalogBatchHandler
{
    // Safe to run again: the upsert matches the paint it wrote before, and each line keeps one result.
    public static async Task Handle(
        ImportCatalogBatch batch, Envelope envelope, IDbConnection db, TimeProvider time, ILogger logger, CancellationToken ct)
    {
        var lastAttempt = envelope.Attempts >= WolverineSetup.MaxAttempts;
        var validator = new CatalogPaintValidator(time);
        var brands = (await db.QueryAsync<(int Id, string Name)>(new CommandDefinition(
                "sp_ListBrands", new { ActiveOnly = false }, commandType: CommandType.StoredProcedure, cancellationToken: ct)))
            .ToDictionary(brand => brand.Name, brand => brand.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var row in batch.Rows)
        {
            string? error;
            try
            {
                error = await ImportAsync(row, brands, validator, db, ct);
            }
            catch (SqlException exception) when (exception.Number is 2601 or 2627)
            {
                error = "Barcode or brand code already used by another paint.";
            }
            // A transient failure escapes so the batch is retried, except on the last attempt.
            catch (Exception exception) when (lastAttempt || !(exception is SqlException sql && WolverineSetup.IsTransient(sql)))
            {
                logger.LogError(exception, "Import {ImportId}: line {RowNumber} failed", batch.ImportId, row.RowNumber);
                error = "Not imported because of an unexpected error.";
            }

            await db.ExecuteAsync(new CommandDefinition(
                "sp_SaveCatalogImportRow",
                new { batch.ImportId, row.RowNumber, BrandName = row.Brand, PaintName = row.Name, Error = Shorten(error) },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
        }
    }

    /// <returns>Why the line was rejected, or null when it was imported.</returns>
    private static async Task<string?> ImportAsync(
        CatalogRow row, Dictionary<string, int> brands, CatalogPaintValidator validator, IDbConnection db, CancellationToken ct)
    {
        if (!brands.TryGetValue(row.Brand, out var brandId))
            return $"Unknown brand '{row.Brand}'.";

        if (!TryNumber(row.RgbR, out var r) || !TryNumber(row.RgbG, out var g) || !TryNumber(row.RgbB, out var b))
            return "rgbR, rgbG and rgbB must be whole numbers.";

        int? year = null;
        if (row.ReleasedYear.Length > 0)
        {
            if (!TryNumber(row.ReleasedYear, out var parsed))
                return "releasedYear must be a whole number.";
            year = parsed;
        }

        var paint = new CatalogPaint
        {
            BrandId = brandId,
            Name = row.Name,
            RgbR = r,
            RgbG = g,
            RgbB = b,
            HexCode = $"#{r:X2}{g:X2}{b:X2}",
            BrandCode = row.BrandCode,
            Barcode = row.Barcode,
            Finish = row.Finish,
            ReleasedYear = year
        };

        // Checked here because procedure parameters cut long text silently.
        var validation = validator.Validate(paint);
        if (!validation.IsValid)
            return string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage));

        await db.ExecuteAsync(new CommandDefinition(
            "sp_UpsertPaint", paint.ToParameters(), commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return null;
    }

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static string? Shorten(string? error) => error is { Length: > 500 } ? error[..500] : error;
}
