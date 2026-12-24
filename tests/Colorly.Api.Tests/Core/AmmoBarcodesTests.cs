using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class AmmoBarcodesTests
{
    // Read off shop pages that show the code and the barcode together.
    [Theory]
    [InlineData("ATOM-20001", "8432074200017")]
    [InlineData("ATOM-20061", "8432074200611")]
    [InlineData("ATOM-20105", "8432074201052")]
    [InlineData("ATOM-20118", "8432074201182")]
    [InlineData("ATOM-20119", "8432074201199")]
    [InlineData("ATOM-20120", "8432074201205")]
    [InlineData("ATOM-20148", "8432074201489")]
    [InlineData("IONIC-0001", "8432074900016")]
    [InlineData("IONIC-0100", "8432074901006")]
    [InlineData("IONIC-0180", "8432074901808")]
    [InlineData(" ionic 0100 ", "8432074901006")] // as a person may type it
    public void The_code_gives_the_barcode_on_the_bottle(string code, string ean)
    {
        Assert.Equal(ean, AmmoBarcodes.FromCode(code));
        Assert.Equal(ean, Gtin.Normalize(ean)); // its check digit is right
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("20061")]       // no range: it could be anything
    [InlineData("ATOM-20713")]  // a set
    [InlineData("IONIC-0500")]  // a set
    [InlineData("IONIC-0000")]
    [InlineData("A.MIG-0050")]  // the older paints are not in the catalog
    public void Anything_that_is_not_a_single_paint_gives_none(string? code) => Assert.Null(AmmoBarcodes.FromCode(code));
}
