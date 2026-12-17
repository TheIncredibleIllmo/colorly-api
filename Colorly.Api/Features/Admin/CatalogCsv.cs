using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;

namespace Colorly.Api.Features.Admin;

/// <summary>One data line of the file, as written. See docs/workflows/database-seeding.md.</summary>
public sealed record CatalogRow(
    int RowNumber, string Brand, string Name, string BrandCode, string Barcode,
    string RgbR, string RgbG, string RgbB, string Finish, string ReleasedYear);

public static class CatalogCsv
{
    private static readonly string[] Columns =
        ["brand", "name", "brandCode", "barcode", "rgbR", "rgbG", "rgbB", "finish", "releasedYear"];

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

            var rows = new List<CatalogRow>();
            while (csv.Read())
            {
                string Field(string column) => csv.GetField(column) ?? "";
                rows.Add(new CatalogRow(csv.Parser.RawRow, Field("brand"), Field("name"), Field("brandCode"),
                    Field("barcode"), Field("rgbR"), Field("rgbG"), Field("rgbB"), Field("finish"), Field("releasedYear")));
            }
            return (rows, null);
        }
        catch (Exception exception) when (exception is CsvHelperException or DecoderFallbackException)
        {
            return ([], "The file is not a readable UTF-8 CSV.");
        }
    }
}
