using Colorly.Core;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Core;

public class PaintFieldsTests
{
    private sealed record TestPaint : PaintFields;

    private sealed class TestPaintValidator(TimeProvider time) : PaintFieldsValidator<TestPaint>(time);

    private static readonly TimeProvider Now = new FixedTime(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly TestPaintValidator Validator = new(Now);

    private static TestPaint Paint() => new() { BrandId = 1, Name = "Leadbelcher" };

    [Fact]
    public void A_paint_with_only_a_brand_and_a_name_is_valid() =>
        Validator.TestValidate(Paint()).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void A_paint_with_no_color_is_valid() =>
        Validator.TestValidate(Paint() with { Category = "Varnish" }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void The_brand_must_be_a_positive_id(int brandId) =>
        Validator.TestValidate(Paint() with { BrandId = brandId }).ShouldHaveValidationErrorFor(p => p.BrandId);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void The_name_is_required(string name) =>
        Validator.TestValidate(Paint() with { Name = name }).ShouldHaveValidationErrorFor(p => p.Name);

    [Fact]
    public void The_name_has_at_most_64_characters()
    {
        Validator.TestValidate(Paint() with { Name = new string('a', 64) }).ShouldNotHaveValidationErrorFor(p => p.Name);
        Validator.TestValidate(Paint() with { Name = new string('a', 65) }).ShouldHaveValidationErrorFor(p => p.Name);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void An_RGB_channel_is_between_0_and_255(int value)
    {
        var result = Validator.TestValidate(Paint() with { RgbR = value, RgbG = 0, RgbB = 0 });

        result.ShouldHaveValidationErrorFor(p => p.RgbR);
    }

    [Fact]
    public void RGB_is_all_three_channels_or_none()
    {
        var result = Validator.TestValidate(Paint() with { RgbR = 10, RgbG = 20 });

        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("all be given, or none"));
    }

    [Theory]
    [InlineData("#FF0000", true)]
    [InlineData("ff0000", false)]
    [InlineData("#FF00", false)]
    [InlineData("#GG0000", false)]
    public void The_hex_must_be_hash_followed_by_six_digits(string hex, bool valid)
    {
        var result = Validator.TestValidate(Paint() with { HexCode = hex });

        Assert.Equal(valid, !result.Errors.Any(e => e.PropertyName == nameof(PaintFields.HexCode)));
    }

    [Fact]
    public void The_hex_and_the_RGB_must_agree()
    {
        var agree = Paint() with { HexCode = "#FF0000", RgbR = 255, RgbG = 0, RgbB = 0 };
        var disagree = agree with { RgbG = 1 };

        Validator.TestValidate(agree).ShouldNotHaveValidationErrorFor(p => p.HexCode);
        Validator.TestValidate(disagree).ShouldHaveValidationErrorFor(p => p.HexCode);
    }

    [Theory]
    [InlineData(1899, false)]
    [InlineData(1900, true)]
    [InlineData(2027, true)]  // next year, with the clock at 2026
    [InlineData(2028, false)]
    public void The_release_year_is_between_1900_and_next_year(int year, bool valid)
    {
        var result = Validator.TestValidate(Paint() with { ReleasedYear = year });

        Assert.Equal(valid, !result.Errors.Any(e => e.PropertyName == nameof(PaintFields.ReleasedYear)));
    }

    [Theory]
    [InlineData("70.951", true)]
    [InlineData("...", false)]
    public void The_brand_code_needs_a_letter_or_a_digit(string code, bool valid)
    {
        var result = Validator.TestValidate(Paint() with { BrandCode = code });

        Assert.Equal(valid, !result.Errors.Any(e => e.PropertyName == nameof(PaintFields.BrandCode)));
    }

    [Fact]
    public void A_paint_has_at_most_ten_packages()
    {
        var packages = Enumerable.Range(1, 11).Select(i => new PackageFields { VolumeMl = i }).ToList();

        Validator.TestValidate(Paint() with { Packages = packages }).ShouldHaveValidationErrorFor(p => p.Packages);
        Validator.TestValidate(Paint() with { Packages = packages[..10] }).ShouldNotHaveValidationErrorFor(p => p.Packages);
    }

    [Fact]
    public void Two_packages_cannot_have_the_same_volume()
    {
        var packages = new[] { new PackageFields { VolumeMl = 17 }, new PackageFields { VolumeMl = 17 } };

        Validator.TestValidate(Paint() with { Packages = packages }).ShouldHaveValidationErrorFor(p => p.Packages);
    }

    [Fact]
    public void Packages_with_an_unknown_volume_are_not_duplicates_of_each_other()
    {
        var packages = new[] { new PackageFields(), new PackageFields() };

        Validator.TestValidate(Paint() with { Packages = packages }).ShouldNotHaveValidationErrorFor(p => p.Packages);
    }

    [Fact]
    public void Two_packages_cannot_have_the_same_barcode_even_when_written_differently()
    {
        var packages = new[]
        {
            new PackageFields { VolumeMl = 17, Barcode = "042100005264" },  // UPC-A
            new PackageFields { VolumeMl = 60, Barcode = "0042100005264" }  // the same code as EAN-13
        };

        Validator.TestValidate(Paint() with { Packages = packages }).ShouldHaveValidationErrorFor(p => p.Packages);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0.5, true)]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    [InlineData(17.25, false)] // more than one decimal
    public void A_package_volume_is_above_0_up_to_5000_with_one_decimal(double volume, bool valid)
    {
        var paint = Paint() with { Packages = [new PackageFields { VolumeMl = (decimal)volume }] };

        var result = Validator.TestValidate(paint);

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void A_package_barcode_must_be_a_valid_GTIN()
    {
        var bad = Paint() with { Packages = [new PackageFields { Barcode = "1234567890123" }] };
        var good = Paint() with { Packages = [new PackageFields { Barcode = "8429551709514" }] };

        Assert.False(Validator.TestValidate(bad).IsValid);
        Assert.True(Validator.TestValidate(good).IsValid);
    }

    // ToParameters returns an anonymous type, which only reflection can read from another assembly.
    private static T? Value<T>(object parameters, string name) =>
        (T?)parameters.GetType().GetProperty(name)!.GetValue(parameters);

    [Fact]
    public void ToParameters_trims_and_turns_blanks_into_null()
    {
        var paint = Paint() with { Name = "  Leadbelcher ", NameEs = "  ", Category = "", BrandCode = " 70.301 " };

        var p = paint.ToParameters();

        Assert.Equal("Leadbelcher", Value<string>(p, "Name"));
        Assert.Null(Value<string>(p, "NameEs"));
        Assert.Null(Value<string>(p, "Category"));
        Assert.Equal("70.301", Value<string>(p, "BrandCode"));
    }

    [Fact]
    public void ToParameters_works_out_the_hex_from_RGB()
    {
        var p = (Paint() with { RgbR = 255, RgbG = 128, RgbB = 0 }).ToParameters();

        Assert.Equal("#FF8000", Value<string>(p, "HexCode"));
    }

    [Fact]
    public void ToParameters_works_out_the_RGB_from_the_hex()
    {
        var p = (Paint() with { HexCode = "#0A0B0C" }).ToParameters();

        Assert.Equal((10, 11, 12), (Value<int?>(p, "RgbR"), Value<int?>(p, "RgbG"), Value<int?>(p, "RgbB")));
    }

    [Fact]
    public void ToParameters_leaves_a_paint_with_no_color_without_one()
    {
        var p = Paint().ToParameters();

        Assert.Null(Value<int?>(p, "RgbR"));
        Assert.Null(Value<string>(p, "HexCode"));
    }

    [Fact]
    public void Other_barcodes_must_be_real_ones_and_are_stored_normalized()
    {
        var paint = Paint() with { OtherBarcodes = ["5011921187126", " 036000291452 "] };
        Validator.TestValidate(paint).ShouldNotHaveAnyValidationErrors();
        Assert.Equal("5011921187126,0036000291452", paint.OtherBarcodesList());
        Assert.Null(Paint().OtherBarcodesList()); // left out: keep what is stored
        Assert.Equal("", (Paint() with { OtherBarcodes = [] }).OtherBarcodesList());

        foreach (string[] refused in (string[][])[["5011921187127"], [""], [.. Enumerable.Repeat("5011921187126", 21)]])
            Validator.TestValidate(Paint() with { OtherBarcodes = refused }).ShouldHaveValidationErrorFor(p => p.OtherBarcodes);
    }
}
