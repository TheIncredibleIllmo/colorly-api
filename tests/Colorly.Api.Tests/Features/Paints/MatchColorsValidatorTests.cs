using Colorly.Api.Features.Paints;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Features.Paints;

public class MatchColorsValidatorTests
{
    private static readonly MatchColorsValidator Validator = new();

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    public void A_palette_has_one_to_twelve_colors(int count, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new MatchColorsQuery { Colors = [.. Enumerable.Repeat("#9A1115", count)] }).IsValid);

    [Fact]
    public void Colors_are_hex_codes_and_the_options_have_bounds()
    {
        Validator.TestValidate(new MatchColorsQuery { Colors = ["#9A1115", "9A1115"] }).ShouldHaveValidationErrorFor("Colors[1]");
        Validator.TestValidate(new MatchColorsQuery { Colors = null! }).ShouldHaveValidationErrorFor("Colors");
        Validator.TestValidate(new MatchColorsQuery { Colors = ["#9A1115"], Take = 6 }).ShouldHaveValidationErrorFor("Take");
        Validator.TestValidate(new MatchColorsQuery { Colors = ["#9A1115"], BrandId = 0 }).ShouldHaveValidationErrorFor("BrandId");
    }
}
