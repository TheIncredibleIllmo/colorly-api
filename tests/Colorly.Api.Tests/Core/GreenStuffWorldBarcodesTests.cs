using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class GreenStuffWorldBarcodesTests
{
    [Theory] // barcodes published by the brand and by shops
    [InlineData("1656", "8436574500158")]
    [InlineData("1657", "8436574500165")]
    [InlineData("1671", "8436574500301")]
    [InlineData("1727", "8436574500868")]
    [InlineData("1778", "8436574501377")]
    [InlineData("1797", "8436574501568")]
    [InlineData("1858", "8436574502176")]
    [InlineData("1877", "8436574502367")]
    [InlineData("2117", "8436574504767")]
    [InlineData("2301", "8436574506600")]
    [InlineData("2454", "8436574508130")]
    [InlineData("2455", "8436574508147")]
    [InlineData("2587", "8436574509465")]
    [InlineData("2639", "8436574509984")]
    [InlineData("2985", "8435646503455")]
    [InlineData("3207", "8435646505671")]
    [InlineData("3481", "8435646508412")]
    [InlineData("3506", "8435646508665")]
    [InlineData("3708", "8435646510682")]
    [InlineData("4148", "8435646515083")]
    [InlineData(" gsw-1778 ", "8436574501377")]
    public void FromCode_gives_the_barcode_on_the_bottle(string code, string ean) =>
        Assert.Equal(ean, GreenStuffWorldBarcodes.FromCode(code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("177")]
    [InlineData("1552")]
    [InlineData("1606")]
    [InlineData("1655")]
    [InlineData("2640")]
    [InlineData("2984")]
    [InlineData("4149")]
    [InlineData("11947")]
    [InlineData("AK1778")]
    public void FromCode_returns_null_for_a_code_no_block_covers(string? code) =>
        Assert.Null(GreenStuffWorldBarcodes.FromCode(code));
}
