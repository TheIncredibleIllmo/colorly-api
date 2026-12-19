using Colorlyb.Core;

namespace Colorlyb.Api.Tests.Core;

public class GtinTests
{
    [Theory]
    [InlineData("8429551709514", "8429551709514")] // EAN-13, valid check digit
    [InlineData("042100005264", "0042100005264")]  // UPC-A gets a leading zero
    [InlineData("96385074", "96385074")]           // EAN-8
    [InlineData("01234565", "01234565")]           // EAN-8 whose first digit is 0 and check digit is valid
    public void Normalize_keeps_a_valid_code_in_its_stored_form(string code, string expected) =>
        Assert.Equal(expected, Gtin.Normalize(code));

    [Theory]
    [InlineData("01234505", "0012000003455")] // UPC-E expanded to UPC-A, then to EAN-13
    public void Normalize_expands_a_UPC_E_code(string code, string expected) =>
        Assert.Equal(expected, Gtin.Normalize(code));

    [Theory]
    [InlineData("8429551709515")] // wrong check digit
    [InlineData("042100005265")]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("84295517095140")] // 14 digits
    [InlineData("84295517O9514")]  // a letter O
    [InlineData("8429 5517 09514")]
    [InlineData("21234567")]       // UPC-E must start with 0 or 1
    public void Normalize_rejects_a_code_that_is_not_valid(string code) =>
        Assert.Null(Gtin.Normalize(code));
}
