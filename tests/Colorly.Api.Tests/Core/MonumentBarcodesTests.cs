using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class MonumentBarcodesTests
{
    [Theory] // barcodes read from bottles and shops
    [InlineData("MPA-001", "628504411018")]
    [InlineData("MPA-002", "628504411025")]
    [InlineData("MPA-005", "628504411056")]
    [InlineData("MPA-019", "628504411193")]
    [InlineData("MPA-045", "628504411452")]
    [InlineData("MPA-054", "628504411544")]
    [InlineData("MPA-064", "628504411643")]
    [InlineData(" mpa-075 ", "628504411759")]
    public void FromCode_gives_the_barcode_on_the_bottle_in_its_stored_form(string code, string upc) =>
        Assert.Equal(Gtin.Normalize(upc), MonumentBarcodes.FromCode(code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("001")]
    [InlineData("MPA-000")]
    [InlineData("MPA-076")]
    [InlineData("MPA-200")]
    [InlineData("MPA-S01")]
    [InlineData("MPAP-002")]
    [InlineData("AMP-002")]
    [InlineData("MEA-001")]
    public void FromCode_returns_null_for_a_code_the_rule_does_not_cover(string? code) =>
        Assert.Null(MonumentBarcodes.FromCode(code));
}
