using Colorly.Api.Common.Filters;
using Colorly.Api.Features.Paints;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Features.Paints;

public class MatchColorValidatorTests
{
    private static readonly MatchColorValidator Validator = new();

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(255, 255, 255)]
    [InlineData(12, 200, 99)]
    public void A_color_inside_0_to_255_is_valid(int r, int g, int b) =>
        Validator.TestValidate(new MatchColorQuery { R = r, G = g, B = b }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Each_channel_is_checked_on_its_own()
    {
        var result = Validator.TestValidate(new MatchColorQuery { R = -1, G = 256, B = 0 });

        result.ShouldHaveValidationErrorFor(q => q.R);
        result.ShouldHaveValidationErrorFor(q => q.G);
        result.ShouldNotHaveValidationErrorFor(q => q.B);
    }
}

public class SuggestMixesValidatorTests
{
    private static readonly SuggestMixesValidator Validator = new();

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(255, 255, 255)]
    public void A_color_inside_0_to_255_is_valid(int r, int g, int b) =>
        Validator.TestValidate(new SuggestMixesQuery { R = r, G = g, B = b }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Each_channel_is_checked_on_its_own()
    {
        var result = Validator.TestValidate(new SuggestMixesQuery { R = -1, G = 0, B = 256 });

        result.ShouldHaveValidationErrorFor(q => q.R);
        result.ShouldNotHaveValidationErrorFor(q => q.G);
        result.ShouldHaveValidationErrorFor(q => q.B);
    }
}

public class MixPaintsValidatorTests
{
    private static readonly MixPaintsValidator Validator = new();

    private static MixPaintsQuery Mix(params (int PaintId, int Parts)[] paints) =>
        new() { Paints = [.. paints.Select(part => new MixPartInput(part.PaintId, part.Parts))] };

    [Fact]
    public void Two_to_six_different_paints_make_a_mix()
    {
        Validator.TestValidate(Mix((1, 1), (2, 20))).ShouldNotHaveAnyValidationErrors();
        Validator.TestValidate(Mix((1, 1), (2, 1), (3, 1), (4, 1), (5, 1), (6, 1))).ShouldNotHaveAnyValidationErrors();

        Validator.TestValidate(Mix((1, 1))).ShouldHaveValidationErrorFor(query => query.Paints);
        Validator.TestValidate(Mix((1, 1), (1, 2))).ShouldHaveValidationErrorFor(query => query.Paints);
        Validator.TestValidate(Mix([.. Enumerable.Range(1, 7).Select(id => (id, 1))])).ShouldHaveValidationErrorFor(query => query.Paints);
    }

    [Fact]
    public void Every_part_is_counted_from_1_to_20_and_a_missing_one_is_an_error_not_a_crash()
    {
        Validator.TestValidate(Mix((1, 0), (2, 21))).ShouldHaveValidationErrorFor("Paints[0].Parts");
        Validator.TestValidate(Mix((0, 1), (2, 1))).ShouldHaveValidationErrorFor("Paints[0].PaintId");
        Assert.False(Validator.TestValidate(new MixPaintsQuery { Paints = null! }).IsValid);
        Assert.False(Validator.TestValidate(new MixPaintsQuery { Paints = [null!, null!] }).IsValid);
    }
}

public class LookupPaintValidatorTests
{
    private static readonly LookupPaintValidator Validator = new();

    [Fact]
    public void A_valid_barcode_is_a_lookup() =>
        Validator.TestValidate(new LookupPaintQuery("8429551709514", null, null, "alice")).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void A_brand_and_a_code_is_a_lookup() =>
        Validator.TestValidate(new LookupPaintQuery(null, 3, "70.951", "alice")).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Nothing_at_all_is_not_a_lookup() =>
        Assert.False(Validator.TestValidate(new LookupPaintQuery(null, null, null, "alice")).IsValid);

    [Fact]
    public void A_barcode_together_with_a_brand_and_code_is_not_a_lookup() =>
        Assert.False(Validator.TestValidate(new LookupPaintQuery("8429551709514", 3, "70.951", "alice")).IsValid);

    [Fact]
    public void A_barcode_must_be_a_valid_GTIN() =>
        Validator.TestValidate(new LookupPaintQuery("8429551709515", null, null, "alice")).ShouldHaveValidationErrorFor(q => q.Barcode);

    [Fact]
    public void A_code_needs_a_brand() =>
        Validator.TestValidate(new LookupPaintQuery(null, null, "70.951", "alice")).ShouldHaveValidationErrorFor(q => q.BrandId);

    [Fact]
    public void A_brand_needs_a_code() =>
        Validator.TestValidate(new LookupPaintQuery(null, 3, null, "alice")).ShouldHaveValidationErrorFor(q => q.Code);

    [Fact]
    public void A_code_of_only_separators_is_refused() =>
        Validator.TestValidate(new LookupPaintQuery(null, 3, "...", "alice")).ShouldHaveValidationErrorFor(q => q.Code);
}

public class PaintFilterValidatorTests
{
    private static readonly SearchPaintsValidator Validator = new();

    [Fact]
    public void The_defaults_are_valid() =>
        Validator.TestValidate(new SearchPaintsQuery()).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("Red")]
    [InlineData("red")]
    [InlineData(" Grey ")]
    [InlineData(null)]
    [InlineData("")]
    public void A_known_color_family_is_valid_in_any_case(string? family) =>
        Validator.TestValidate(new SearchPaintsQuery { ColorFamily = family }).ShouldNotHaveValidationErrorFor(q => q.ColorFamily);

    [Fact]
    public void An_unknown_color_family_is_refused() =>
        Validator.TestValidate(new SearchPaintsQuery { ColorFamily = "Turquoise" }).ShouldHaveValidationErrorFor(q => q.ColorFamily);

    [Theory]
    [InlineData("name", true)]
    [InlineData("COLOR", true)]
    [InlineData("default", true)]
    [InlineData("price", false)]
    public void The_sort_must_be_one_the_database_knows(string sort, bool valid)
    {
        var result = Validator.TestValidate(new SearchPaintsQuery { Sort = sort });

        Assert.Equal(valid, !result.Errors.Any(e => e.PropertyName == nameof(SearchPaintsQuery.Sort)));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(101, false)]
    public void Take_is_between_1_and_100(int take, bool valid)
    {
        var result = Validator.TestValidate(new SearchPaintsQuery { Take = take });

        Assert.Equal(valid, !result.Errors.Any(e => e.PropertyName == nameof(SearchPaintsQuery.Take)));
    }

    [Fact]
    public void Skip_cannot_be_negative() =>
        Validator.TestValidate(new SearchPaintsQuery { Skip = -1 }).ShouldHaveValidationErrorFor(q => q.Skip);

    [Fact]
    public void The_search_text_has_at_most_64_characters()
    {
        Validator.TestValidate(new SearchPaintsQuery { Q = new string('a', 64) }).ShouldNotHaveValidationErrorFor(q => q.Q);
        Validator.TestValidate(new SearchPaintsQuery { Q = new string('a', 65) }).ShouldHaveValidationErrorFor(q => q.Q);
    }

    [Fact]
    public void ColorFamilies_finds_a_family_whatever_the_case() =>
        Assert.Equal("Blue", ColorFamilies.Find(" blue "));

    [Fact]
    public void PaintSorts_turns_a_name_into_the_code_the_procedures_take()
    {
        Assert.Equal(0, PaintSorts.ToCode(null));
        Assert.Equal(0, PaintSorts.ToCode("unknown"));
        Assert.Equal(3, PaintSorts.ToCode(" Color "));
        Assert.Equal(4, PaintSorts.ToCode("NEWEST"));
        Assert.Equal(5, PaintSorts.ToCode("barcode")); // the two the catalog list adds for Admin's columns
        Assert.Equal(6, PaintSorts.ToCode("brand"));
        Assert.DoesNotContain("category", PaintSorts.All); // a category is a filter, not a sort
    }

    [Fact]
    public void ColorFamilies_also_finds_None_for_paints_with_no_color()
    {
        Assert.Equal("None", ColorFamilies.Find(" NONE "));
        Assert.DoesNotContain(ColorFamilies.None, ColorFamilies.All); // a paint is never sorted into it
    }

    [Theory]
    [InlineData("None", true)]
    [InlineData("none", true)]
    [InlineData("Teal", false)]
    public void The_color_family_filter_accepts_None(string family, bool valid) =>
        Assert.Equal(valid, Validator.TestValidate(new SearchPaintsQuery { ColorFamily = family }).IsValid);
}
