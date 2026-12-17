using System.Globalization;
using System.Text;
using System.Text.Json;
using Colorly.Core;
using CsvHelper;
using CsvHelper.Configuration;

namespace Colorly.Api.Features.Admin;

public static class CatalogCsv
{
    private static readonly string[] Columns =
        ["brand", "name", "brandCode", "barcode", "rgbR", "rgbG", "rgbB", "finish", "releasedYear"];

    // Not required, so a file made before categories existed still imports.
    private const string CategoryColumn = "category";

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
            var missing = Columns.Where(column => !header.Contains(column)).ToList();
            if (missing.Count > 0)
                return ([], $"Missing columns: {string.Join(", ", missing)}.");

            var hasCategory = header.Contains(CategoryColumn);
            var rows = new List<CatalogRow>();
            while (csv.Read())
            {
                string Field(string column)
                {
                    var value = csv.GetField(column) ?? "";
                    return value.Length > MaxFieldLength ? value[..MaxFieldLength] : value;
                }
                rows.Add(new CatalogRow(csv.Parser.RawRow, Field("brand"), Field("name"), Field("brandCode"),
                    Field("barcode"), Field("rgbR"), Field("rgbG"), Field("rgbB"), Field("finish"), Field("releasedYear"),
                    hasCategory ? Field(CategoryColumn) : ""));
            }
            return (rows, null);
        }
        catch (Exception exception) when (exception is CsvHelperException or DecoderFallbackException)
        {
            return ([], "The file is not a readable UTF-8 CSV.");
        }
    }
}
