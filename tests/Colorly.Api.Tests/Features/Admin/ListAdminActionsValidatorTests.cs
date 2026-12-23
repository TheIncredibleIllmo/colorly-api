using Colorly.Api.Features.Admin;

namespace Colorly.Api.Tests.Features.Admin;

public class ListAdminActionsValidatorTests
{
    private static readonly ListAdminActionsValidator Validator = new();

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(500, 100, true)]
    [InlineData(-1, 20, false)]
    [InlineData(0, 0, false)]
    [InlineData(0, 101, false)]
    public void A_page_starts_at_zero_or_later_and_has_1_to_100_rows(int skip, int take, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new ListAdminActionsQuery(skip, take)).IsValid);
}
