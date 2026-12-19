using System.Globalization;
using System.Text;
using System.Text.Json;
using Colorlyb.Core;
using CsvHelper;
using CsvHelper.Configuration;

namespace Colorlyb.Api.Features.Admin;

public static class CatalogCsv
{
    // Only these two are needed on every file. The rest may be left out, and a missing column reads as blank cells.
    private static readonly string[] RequiredColumns = ["brand", "name"];

    private static readonly string[] OptionalColumns =
    [
        "nameEs", "brandCode", "category", "hex", "rgbR", "rgbG", "rgbB", "barcode", "finish", "releasedYear",
        "volumeMl", "packageCode"
    ];

    // Longer than any valid value, so a cut field still fails validation, and one row always fits in a message.
    private const int MaxFieldLength = 200;

    private const int MaxRowsPerBatch = 100;

    // A Service Bus message is limited to 256 KB.
    private const int MaxBatchBytes = 192 * 1024;

    /// <summary>Splits the rows into queue messages.</summary>
    public static IEnumerable<CatalogRow[]> Batches(IReadOnlyList<CatalogRow> rows)
    {
        var batch = new List<CatalogRow>();
        var bytes = 0;
        foreach (var row in rows)
        {
            var size = JsonSerializer.SerializeToUtf8Bytes(row, JsonSerializerOptions.Web).Length;
            if (batch.Count == MaxRowsPerBatch || (batch.Count > 0 && bytes + size > MaxBatchBytes))
            {
                yield return [.. batch];
                batch.Clear();
                bytes = 0;
            }
            batch.Add(row);
            bytes += size;
        }
        if (batch.Count > 0)
            yield return [.. batch];
    }

    /// <returns>The rows, or why the file as a whole cannot be imported.</returns>
    public static (IReadOnlyList<CatalogRow> Rows, string? Error) Read(Stream stream)
    {
        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            PrepareHeaderForMatch = header => header.Header.Trim().ToLowerInvariant(),
            TrimOptions = TrimOptions.Trim,
            MissingFieldFound = null // a short row fails its own validation, not the whole file
        };

        try
        {
            using var reader = new StreamReader(stream, new UTF8Encoding(false, throwOnInvalidBytes: true));
            using var csv = new CsvReader(reader, configuration);

            if (!csv.Read() || !csv.ReadHeader())
                return ([], "The file is empty.");

            var header = csv.HeaderRecord!.Select(column => column.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = RequiredColumns.Where(column => !header.Contains(column)).ToList();
            if (missing.Count > 0)
                return ([], $"Missing columns: {string.Join(", ", missing)}.");

            // A column the import does not know is an error, not something to skip: a misspelled header would
            // otherwise import the whole file without that data.
            var known = RequiredColumns.Concat(OptionalColumns).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var unknown = header.Where(column => !known.Contains(column)).ToList();
            if (unknown.Count > 0)
                return ([], $"Unknown columns: {string.Join(", ", unknown)}. Known columns: {string.Join(", ", RequiredColumns.Concat(OptionalColumns))}.");

            var rows = new List<CatalogRow>();
            while (csv.Read())
            {
                string Field(string column)
                {
                    if (!header.Contains(column))
                        return "";
                    var value = csv.GetField(column) ?? "";
                    return value.Length > MaxFieldLength ? value[..MaxFieldLength] : value;
                }
                rows.Add(new CatalogRow(csv.Parser.RawRow, Field("brand"), Field("name"), Field("brandCode"),
                    Field("barcode"), Field("rgbR"), Field("rgbG"), Field("rgbB"), Field("finish"), Field("releasedYear"),
                    Field("category"), Field("volumeMl"), Field("packageCode"), Field("hex"), Field("nameEs")));
            }
            return (rows, null);
        }
        catch (Exception exception) when (exception is CsvHelperException or DecoderFallbackException)
        {
            return ([], "The file is not a readable UTF-8 CSV.");
        }
    }
}
