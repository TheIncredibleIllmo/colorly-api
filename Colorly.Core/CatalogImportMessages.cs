namespace Colorly.Core;

/// <summary>One data line of the file, as written. See docs/workflows/database-seeding.md.</summary>
public sealed record CatalogRow(
    int RowNumber, string Brand, string Name, string BrandCode, string Barcode,
    string RgbR, string RgbG, string RgbB, string Finish, string ReleasedYear,
    string Category = ""); // last, and optional, so a message queued before categories still reads

/// <summary>The queue message: the API publishes it as JSON, the Function reads it.</summary>
public sealed record ImportCatalogBatch(int ImportId, CatalogRow[] Rows);

public static class CatalogImportQueue
{
    public const string Name = "catalog-import";

    /// <summary>The queue's MaxDeliveryCount, set in the AppHost and in the test emulator.</summary>
    public const int MaxDeliveries = 10;
}
