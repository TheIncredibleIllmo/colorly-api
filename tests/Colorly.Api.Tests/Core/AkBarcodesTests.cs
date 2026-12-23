using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class AkBarcodesTests
{
    [Theory] // barcodes read from a bottle (AK11233) and shops
    [InlineData("AK11029", "8435568302624")]
    [InlineData("AK11050", "8435568302839")]
    [InlineData("AK11100", "8435568303331")]
    [InlineData("AK11150", "8435568303836")]
    [InlineData("AK11151", "8435568303843")]
    [InlineData("AK11220", "8435568304536")]
    [InlineData("AK11230", "8435568304635")]
    [InlineData("AK11233", "8435568304666")]
    [InlineData("AK11237", "8435568306844")]
    [InlineData("AK11240", "8435568306875")]
    [InlineData("AK11242", "8435568306899")]
    [InlineData("AK11301", "8435568309647")]
    [InlineData("AK11359", "8435568310223")]
    [InlineData("AK11360", "8435568310230")]
    [InlineData("AK11368", "8435568310315")]
    [InlineData("AK11373", "8435568310360")]
    [InlineData("AK11375", "8435568310384")]
    [InlineData("AK11381", "8435568311374")]
    [InlineData("AK11387", "8435568311435")]
    [InlineData("AK11401", "8435568310674")]
    [InlineData("AK11407", "8435568310735")]
    [InlineData("AK11411", "8435568310773")]
    [InlineData("AK11440", "8435568311060")]
    [InlineData("AK11801", "8435568314658")]
    [InlineData("AK11878", "8435568315426")]
    [InlineData("AK11920", "8435568315846")]
    [InlineData(" ak-11233 ", "8435568304666")]
    public void FromCode_gives_the_barcode_on_the_bottle(string code, string ean) =>
        Assert.Equal(ean, AkBarcodes.FromCode(code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("11233")]
    [InlineData("AK11000")]
    [InlineData("AK11245")]
    [InlineData("AK11270")]
    [InlineData("AK11376")]
    [InlineData("AK11380")]
    [InlineData("AK11388")]
    [InlineData("AK11500")]
    [InlineData("AK11921")]
    [InlineData("AK2271")]
    public void FromCode_returns_null_for_a_code_no_block_covers(string? code) =>
        Assert.Null(AkBarcodes.FromCode(code));
}
