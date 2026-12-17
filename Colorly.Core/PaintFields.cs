using FluentValidation;

namespace Colorly.Core;

/// <summary>What an Admin enters for a paint; shared by create and edit.</summary>
public abstract record PaintFields
{
    public required int BrandId { get; init; }
    public required string Name { get; init; }
    public required int RgbR { get; init; }
    public required int RgbG { get; init; }
    public required int RgbB { get; init; }
    public required string HexCode { get; init; }
    public string? BrandCode { get; init; }
    public string? Barcode { get; init; }
    public string? Category { get; init; }
    public string? Finish { get; init; }
    public int? ReleasedYear { get; init; }

    /// <summary>The values as stored: trimmed, blanks as null, barcode normalized. Call after validation.</summary>
    public object ToParameters() => new
    {
        BrandId,
        Name = Name.Trim(),
        RgbR,
        RgbG,
        RgbB,
        HexCode = HexCode.ToUpperInvariant(),
        BrandCode = Blank(BrandCode),
        Barcode = Blank(Barcode) is { } barcode ? Gtin.Normalize(barcode) : null,
        Category = Blank(Category),
        Finish = Blank(Finish),
        ReleasedYear
    };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public abstract class PaintFieldsValidator<T> : AbstractValidator<T> where T : PaintFields
{
    protected PaintFieldsValidator(TimeProvider time)
    {
        RuleFor(paint => paint.BrandId).GreaterThan(0);
        RuleFor(paint => paint.Name).NotEmpty().MaximumLength(64);
        RuleFor(paint => paint.RgbR).InclusiveBetween(0, 255);
        RuleFor(paint => paint.RgbG).InclusiveBetween(0, 255);
        RuleFor(paint => paint.RgbB).InclusiveBetween(0, 255);
        RuleFor(paint => paint.HexCode)
            .Must((paint, hex) => string.Equals(hex, $"#{paint.RgbR:X2}{paint.RgbG:X2}{paint.RgbB:X2}", StringComparison.OrdinalIgnoreCase))
            .WithMessage("HexCode must be '#RRGGBB' and match the RGB values.");
        RuleFor(paint => paint.BrandCode)
            .MaximumLength(32)
            .Must(code => string.IsNullOrWhiteSpace(code) || code.Any(char.IsLetterOrDigit))
            .WithMessage("BrandCode must contain letters or digits.");
        RuleFor(paint => paint.Barcode)
            .Must(barcode => string.IsNullOrWhiteSpace(barcode) || Gtin.Normalize(barcode.Trim()) is not null)
            .WithMessage("Barcode must be a valid EAN-13, EAN-8, UPC-A or UPC-E code.");
        RuleFor(paint => paint.Category).MaximumLength(64);
        RuleFor(paint => paint.Finish).MaximumLength(64);
        RuleFor(paint => paint.ReleasedYear)
            .Must(year => year is null || (year >= 1900 && year <= time.GetUtcNow().Year + 1))
            .WithMessage("ReleasedYear must be between 1900 and next year.");
    }
}
