using System.Data;
using System.Globalization;
using Colorly.Core.Search;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Colorly.Core;

public sealed record CatalogPaint : PaintFields;

public sealed class CatalogPaintValidator(TimeProvider time) : PaintFieldsValidator<CatalogPaint>(time);

/// <summary>
/// Imports one batch and records a result per line. Safe to run again: the upsert matches the paint it wrote
/// before, and each line keeps one result.
/// </summary>
public static class CatalogImporter
{
    /// <summary>What sp_UpsertPaint raises when another paint has the barcode, as its own or as an older one.</summary>
    private const int BarcodeTaken = 50409;

    public static async Task ImportAsync(
        ImportCatalogBatch batch, bool lastAttempt, IDbConnection db, IPaintSearch search, TimeProvider time, ILogger logger, CancellationToken ct)
    {
        var validator = new CatalogPaintValidator(time);
        var brands = (await db.QueryAsync<(int Id, string Name)>(new CommandDefinition(
                "sp_ListBrands", new { ActiveOnly = false }, commandType: CommandType.StoredProcedure, cancellationToken: ct)))
            .ToDictionary(brand => brand.Name, brand => brand.Id, StringComparer.OrdinalIgnoreCase);

        var imported = new List<int>();
        foreach (var row in batch.Rows)
        {
            string? error;
            var cancelled = false;
            try
            {
                int? paintId;
                (error, paintId, cancelled) = await ImportRowAsync(batch.ImportId, row, brands, validator, db, ct);
                if (paintId is { } id)
                    imported.Add(id);
            }
            catch (SqlException exception) when (exception.Number is 2601 or 2627 or BarcodeTaken)
            {
                error = "Barcode, brand code or volume already used by another paint or package.";
            }
            // A transient failure escapes so the message is redelivered, except on the last delivery.
            catch (Exception exception) when (lastAttempt || !(exception is SqlException sql && SqlErrors.IsTransient(sql)))
            {
                logger.LogError(exception, "Import {ImportId}: line {RowNumber} failed", batch.ImportId, row.RowNumber);
                error = "Not imported because of an unexpected error.";
            }

            await db.ExecuteAsync(new CommandDefinition(
                "sp_SaveCatalogImportRow",
                new { batch.ImportId, row.RowNumber, BrandName = row.Brand, PaintName = row.Name, Error = Shorten(error), Cancelled = cancelled },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
        }

        // The rows are in SQL Server; the search index follows. A failure there is logged and never fails the batch.
        await search.SyncAsync(imported, ct);
    }

    /// <returns>
    /// Why the line was rejected, or null and the paint's id when it was imported. Cancelled is true when an Admin cancelled
    /// the import: the line is skipped, which is neither an error nor an import.
    /// </returns>
    private static async Task<(string? Error, int? PaintId, bool Cancelled)> ImportRowAsync(
        int importId, CatalogRow row, Dictionary<string, int> brands, CatalogPaintValidator validator, IDbConnection db, CancellationToken ct)
    {
        if (!brands.TryGetValue(row.Brand, out var brandId))
            return ($"Unknown brand '{row.Brand}'.", null, false);

        // A color is RGB or hex, or none at all (a varnish or a medium); a half-filled one is caught by the validator.
        if (!TryOptionalNumber(row.RgbR, out var r) || !TryOptionalNumber(row.RgbG, out var g) || !TryOptionalNumber(row.RgbB, out var b))
            return ("rgbR, rgbG and rgbB must be whole numbers.", null, false);

        int? year = null;
        if (row.ReleasedYear.Length > 0)
        {
            if (!TryNumber(row.ReleasedYear, out var parsed))
                return ("releasedYear must be a whole number.", null, false);
            year = parsed;
        }

        decimal? volume = null;
        if (row.VolumeMl.Length > 0)
        {
            if (!decimal.TryParse(row.VolumeMl, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
                return ("volumeMl must be a number such as 17 or 17.5.", null, false);
            volume = parsed;
        }

        var package = new PackageFields { VolumeMl = volume, PackageCode = row.PackageCode, Barcode = row.Barcode };
        var paint = new CatalogPaint
        {
            BrandId = brandId,
            Name = row.Name,
            NameEs = row.NameEs,
            RgbR = r,
            RgbG = g,
            RgbB = b,
            HexCode = row.Hex,
            BrandCode = row.BrandCode,
            Category = row.Category,
            Finish = row.Finish,
            ReleasedYear = year,
            Packages = volume is null && row.PackageCode.Length == 0 && row.Barcode.Length == 0 ? null : [package]
        };

        // Checked here because procedure parameters cut long text silently.
        var validation = validator.Validate(paint);
        if (!validation.IsValid)
            return (string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage)), null, false);

        // The file's barcode wins. Without one, the brand's own rule (if it has one) fills it, from the code printed on this bottle.
        var barcode = PaintFields.NormalizedBarcode(package.Barcode);
        var derived = false;
        if (barcode is null)
        {
            barcode = DerivedBarcode(row.Brand, PaintFields.Blank(package.PackageCode) ?? PaintFields.Blank(row.BrandCode));
            derived = barcode is not null;
        }

        var parameters = new DynamicParameters(paint.ToParameters());
        parameters.Add("VolumeMl", package.VolumeMl);
        parameters.Add("PackageCode", PaintFields.Blank(package.PackageCode));
        parameters.Add("Barcode", barcode);
        parameters.Add("BarcodeDerived", derived);
        parameters.Add("ImportId", importId);
        parameters.Add("RowNumber", row.RowNumber);
        var paintId = await db.QuerySingleAsync<int?>(new CommandDefinition(
            "sp_UpsertPaint", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        // No id: the import was cancelled and the procedure did nothing for this line.
        return paintId is null ? (null, null, true) : (null, paintId, false);
    }

    private static string? DerivedBarcode(string brand, string? code) =>
        brand.Equals(VallejoBarcodes.BrandName, StringComparison.OrdinalIgnoreCase) ? VallejoBarcodes.FromCode(code)
        : brand.Equals(MonumentBarcodes.BrandName, StringComparison.OrdinalIgnoreCase) ? MonumentBarcodes.FromCode(code)
        : brand.Equals(AkBarcodes.BrandName, StringComparison.OrdinalIgnoreCase) ? AkBarcodes.FromCode(code)
        : brand.Equals(GreenStuffWorldBarcodes.BrandName, StringComparison.OrdinalIgnoreCase) ? GreenStuffWorldBarcodes.FromCode(code)
        : brand.Equals(AmmoBarcodes.BrandName, StringComparison.OrdinalIgnoreCase) ? AmmoBarcodes.FromCode(code)
        : null;

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>A blank cell is no value, which is not an error.</summary>
    private static bool TryOptionalNumber(string text, out int? value)
    {
        value = null;
        if (text.Length == 0)
            return true;
        if (!TryNumber(text, out var number))
            return false;
        value = number;
        return true;
    }

    private static string? Shorten(string? error) => error is { Length: > 500 } ? error[..500] : error;
}
