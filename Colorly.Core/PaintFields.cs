using System.Data;
using Dapper;
using FluentValidation;

namespace Colorly.Core;

/// <summary>
/// One bottle of a paint. Most paints come in one size; primers and auxiliary products come in several (17, 60,
/// 250 ml), each with its own barcode and often its own printed code.
/// </summary>
public sealed record PackageFields
{
    /// <summary>How much the bottle holds, in millilitres; null when not known.</summary>
    public decimal? VolumeMl { get; init; }

    /// <summary>The code printed on this bottle when it differs from the paint's BrandCode (60 ml primer 73.602 for paint 70.602).</summary>
    public string? PackageCode { get; init; }

    public string? Barcode { get; init; }
}

/// <summary>What an Admin enters for a paint; shared by create and edit.</summary>
public abstract record PaintFields
{
    public required int BrandId { get; init; }
    /// <summary>The English name, the one shown when no other language is asked for.</summary>
    public required string Name { get; init; }

    /// <summary>The Spanish name, when the brand gives one.</summary>
    public string? NameEs { get; init; }

    /// <summary>
    /// The color, as RGB or as hex (or both, which must agree). A paint with no color, such as a varnish or a medium,
    /// leaves all of them out.
    /// </summary>
    public int? RgbR { get; init; }
    public int? RgbG { get; init; }
    public int? RgbB { get; init; }
    public string? HexCode { get; init; }
    public string? BrandCode { get; init; }
    public string? Category { get; init; }
    public string? Finish { get; init; }
    public int? ReleasedYear { get; init; }

    /// <summary>The bottles; on an edit this is the whole set. Leave out for a paint whose bottles are not known.</summary>
    public IReadOnlyList<PackageFields>? Packages { get; init; }

    /// <summary>
    /// Other barcodes the same bottles have carried: brands change them over the years, and a scan should find the paint by
    /// any of them. On an edit this is the whole set; leave it out to keep what is stored.
    /// </summary>
    public IReadOnlyList<string>? OtherBarcodes { get; init; }

    /// <summary>The paint's own values as stored: trimmed, blanks as null. Call after validation. The bottles go separately, see <see cref="PackagesTable"/>.</summary>
    public object ToParameters()
    {
        // Whichever of RGB and hex was given, the other is worked out; none given is a paint with no color.
        int r = 0, g = 0, b = 0;
        bool hasColor;
        if (RgbR is { } red && RgbG is { } green && RgbB is { } blue)
        {
            (r, g, b) = (red, green, blue);
            hasColor = true;
        }
        else
            hasColor = HexColor.TryParse(Blank(HexCode), out r, out g, out b);

        return new
        {
            BrandId,
            Name = Name.Trim(),
            NameEs = Blank(NameEs),
            RgbR = hasColor ? r : (int?)null,
            RgbG = hasColor ? g : (int?)null,
            RgbB = hasColor ? b : (int?)null,
            HexCode = hasColor ? HexColor.Format(r, g, b) : null,
            BrandCode = Blank(BrandCode),
            Category = Blank(Category),
            Finish = Blank(Finish),
            ReleasedYear
        };
    }

    /// <summary>The bottles as the table-valued parameter of sp_CreatePaint and sp_UpdatePaint: values as stored, barcode normalized.</summary>
    public SqlMapper.ICustomQueryParameter PackagesTable()
    {
        var table = new DataTable();
        table.Columns.Add("VolumeMl", typeof(decimal));
        table.Columns.Add("PackageCode", typeof(string));
        table.Columns.Add("Barcode", typeof(string));
        foreach (var package in Packages ?? [])
            table.Rows.Add(
                (object?)package.VolumeMl ?? DBNull.Value,
                (object?)Blank(package.PackageCode) ?? DBNull.Value,
                (object?)NormalizedBarcode(package.Barcode) ?? DBNull.Value);
        return table.AsTableValuedParameter("dbo.PaintPackageTableType");
    }

    /// <summary>The other barcodes as sp_CreatePaint and sp_UpdatePaint take them: normalized, comma-separated, null for "not given".</summary>
    public string? OtherBarcodesList() => OtherBarcodes is null ? null : string.Join(',', OtherBarcodes.Select(NormalizedBarcode));

    internal static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static string? NormalizedBarcode(string? barcode) => Blank(barcode) is { } code ? Gtin.Normalize(code) : null;
}

public sealed class PackageFieldsValidator : AbstractValidator<PackageFields>
{
    public PackageFieldsValidator()
    {
        RuleFor(package => package.VolumeMl)
            .Must(volume => volume is null || (volume > 0 && volume <= 5000 && decimal.Round(volume.Value, 1) == volume))
            .WithMessage("VolumeMl must be a number of millilitres above 0, up to 5000, with at most one decimal.");
        RuleFor(package => package.PackageCode)
            .MaximumLength(BrandCodes.MaxLength)
            .Must(code => string.IsNullOrWhiteSpace(code) || code.Any(char.IsLetterOrDigit))
            .WithMessage("PackageCode must contain letters or digits.");
        RuleFor(package => package.Barcode)
            .Must(barcode => string.IsNullOrWhiteSpace(barcode) || Gtin.Normalize(barcode.Trim()) is not null)
            .WithMessage("Barcode must be a valid EAN-13, EAN-8, UPC-A or UPC-E code.");
    }
}

public abstract class PaintFieldsValidator<T> : AbstractValidator<T> where T : PaintFields
{
    private const int MaxPackages = 10, MaxOtherBarcodes = 20;

    // Null (unknown) values are not duplicates of each other.
    private static bool Distinct<TValue>(IEnumerable<TValue?> values) =>
        values.Where(value => value is not null).GroupBy(value => value).All(group => group.Count() == 1);

    protected PaintFieldsValidator(TimeProvider time)
    {
        RuleFor(paint => paint.BrandId).GreaterThan(0);
        RuleFor(paint => paint.Name).NotEmpty().MaximumLength(64);
        RuleFor(paint => paint.NameEs).MaximumLength(64);
        RuleFor(paint => paint.RgbR).InclusiveBetween(0, 255);
        RuleFor(paint => paint.RgbG).InclusiveBetween(0, 255);
        RuleFor(paint => paint.RgbB).InclusiveBetween(0, 255);
        RuleFor(paint => paint.RgbR)
            .Must((paint, _) => (paint.RgbR is null) == (paint.RgbG is null) && (paint.RgbG is null) == (paint.RgbB is null))
            .WithMessage("RgbR, RgbG and RgbB must all be given, or none of them.");
        RuleFor(paint => paint.HexCode)
            .Must((paint, hex) => string.IsNullOrWhiteSpace(hex)
                || (HexColor.TryParse(hex.Trim(), out var r, out var g, out var b)
                    && (paint.RgbR is null || (paint.RgbR == r && paint.RgbG == g && paint.RgbB == b))))
            .WithMessage("HexCode must be '#RRGGBB' and match the RGB values.");
        RuleFor(paint => paint.BrandCode)
            .MaximumLength(32)
            .Must(code => string.IsNullOrWhiteSpace(code) || code.Any(char.IsLetterOrDigit))
            .WithMessage("BrandCode must contain letters or digits.");
        RuleForEach(paint => paint.Packages).SetValidator(new PackageFieldsValidator());
        RuleFor(paint => paint.Packages)
            .Must(packages => packages is null || packages.Count <= MaxPackages)
            .WithMessage($"A paint has at most {MaxPackages} packages.")
            .Must(packages => packages is null || Distinct(packages.Select(package => package.VolumeMl)))
            .WithMessage("Two packages cannot have the same VolumeMl.")
            .Must(packages => packages is null || Distinct(packages.Select(package => PaintFields.NormalizedBarcode(package.Barcode))))
            .WithMessage("Two packages cannot have the same Barcode.");
        RuleFor(paint => paint.OtherBarcodes)
            .Must(barcodes => barcodes is null || barcodes.Count <= MaxOtherBarcodes)
            .WithMessage($"A paint has at most {MaxOtherBarcodes} other barcodes.")
            .Must(barcodes => barcodes is null || barcodes.All(barcode => PaintFields.NormalizedBarcode(barcode) is not null))
            .WithMessage("Every other barcode must be a valid EAN-13, EAN-8, UPC-A or UPC-E code.");
        RuleFor(paint => paint.Category).MaximumLength(64);
        RuleFor(paint => paint.Finish).MaximumLength(64);
        RuleFor(paint => paint.ReleasedYear)
            .Must(year => year is null || (year >= 1900 && year <= time.GetUtcNow().Year + 1))
            .WithMessage("ReleasedYear must be between 1900 and next year.");
    }
}
