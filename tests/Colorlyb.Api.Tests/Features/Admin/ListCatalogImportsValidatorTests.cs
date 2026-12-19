using Colorlyb.Api.Features.Admin;

namespace Colorlyb.Api.Tests.Features.Admin;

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
}
