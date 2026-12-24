namespace Colorly.Api.Common.Contracts;

public record PaintDto
{
    public required int Id { get; init; }
    public required int BrandId { get; init; }
    public required string Brand { get; init; }
    /// <summary>The English name.</summary>
    public required string Name { get; init; }

    /// <summary>The Spanish name, when the brand gives one; show it instead of Name in the Spanish locale and fall back to Name.</summary>
    public string? NameEs { get; init; }
    public string? BrandCode { get; init; }
    /// <summary>The brand's range, such as Model Color or Base. Not the finish.</summary>
    public string? Category { get; init; }
    public string? Finish { get; init; }
    /// <summary>The family a painter would call its color (Red, Blue, Brown, White, ...), worked out from the LAB color. A guide.</summary>
    public string? ColorFamily { get; init; }
    /// <summary>Null for a paint with no color, such as a varnish or a medium.</summary>
    public string? HexCode { get; init; }
    public short? RgbR { get; init; }
    public short? RgbG { get; init; }
    public short? RgbB { get; init; }
    public short? ReleasedYear { get; init; }
    public required bool IsDiscontinued { get; init; }
}

/// <summary>One bottle of a paint: its size, the code printed on it and its barcode.</summary>
public sealed record PaintPackageDto
{
    public required int Id { get; init; }

    /// <summary>Millilitres; null when not known.</summary>
    public decimal? VolumeMl { get; init; }

    /// <summary>The code printed on this bottle when it differs from the paint's own BrandCode (60 ml primer 73.602 of paint 70.602).</summary>
    public string? PackageCode { get; init; }

    /// <summary>Normalized to EAN-13 (or EAN-8).</summary>
    public string? Barcode { get; init; }

    /// <summary>The import worked this barcode out from the brand's code instead of reading it from a bottle, so it may be wrong.</summary>
    public required bool BarcodeDerived { get; init; }
}

/// <summary>A paint with the bottles it is sold in.</summary>
public record PaintWithPackagesDto : PaintDto
{
    public IReadOnlyList<PaintPackageDto> Packages { get; init; } = [];

    /// <summary>Other barcodes its bottles have carried over the years; a scan finds the paint by any of them.</summary>
    public IReadOnlyList<string> OtherBarcodes { get; init; } = [];
}

/// <summary>A paint in a list, with the signed-in caller's marks on it.</summary>
public sealed record PaintListItemDto : PaintDto
{
    /// <summary>Null when the caller is not signed in.</summary>
    public bool? IsFavorite { get; init; }

    /// <summary>In the caller's Existences. Null when the caller is not signed in.</summary>
    public bool? InExistences { get; init; }

    /// <summary>When the paint was added to the catalog (UTC). Only the catalog list (GET /paints) fills it; Favorites leaves it null.</summary>
    public DateTimeOffset? CreatedAt { get; init; }

    /// <summary>The barcode of the paint's first bottle. Only the catalog list (GET /paints) fills it; Favorites and Existences leave it null.</summary>
    public string? Barcode { get; init; }
}
