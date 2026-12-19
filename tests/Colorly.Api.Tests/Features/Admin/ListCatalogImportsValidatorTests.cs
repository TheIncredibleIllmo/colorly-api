using Colorly.Api.Features.Admin;

namespace Colorly.Api.Tests.Features.Admin;

public class ListCatalogImportsValidatorTests
{
    private static readonly ListCatalogImportsValidator Validator = new();

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(ListCatalogImportsValidator.MaxTake, true)]
    [InlineData(ListCatalogImportsValidator.MaxTake + 1, false)]
    public void Take_is_between_1_and_the_maximum(int take, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new ListCatalogImportsQuery(take)).IsValid);

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(500, true)]
    public void Skip_cannot_be_negative(int skip, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new ListCatalogImportsQuery(20, skip)).IsValid);
}
