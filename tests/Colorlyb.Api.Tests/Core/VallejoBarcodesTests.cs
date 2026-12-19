using Colorlyb.Core;

namespace Colorlyb.Api.Tests.Core;

public class VallejoBarcodesTests
{
    [Theory]
    [InlineData("70.951", "8429551709514")] // the example in the class comment
    [InlineData(" 70.951 ", "8429551709514")]
    public void FromCode_builds_the_EAN_13_from_the_product_code(string code, string expected) =>
        Assert.Equal(expected, VallejoBarcodes.FromCode(code));

    [Fact]
    public void FromCode_gives_a_code_that_is_a_valid_GTIN() =>
        Assert.NotNull(Gtin.Normalize(VallejoBarcodes.FromCode("72.001")!));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("70951")]
    [InlineData("7.0951")]
    [InlineData("70.95")]
    [InlineData("AK11001")]
    public void FromCode_returns_null_when_the_code_is_not_shaped_like_70_951(string? code) =>
        Assert.Null(VallejoBarcodes.FromCode(code));
}
