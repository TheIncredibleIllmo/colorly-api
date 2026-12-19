using Colorlyb.Api.Features.Users;

namespace Colorlyb.Api.Tests.Features.Users;

public class SetPreferredLocaleValidatorTests
{
    private static readonly SetPreferredLocaleValidator Validator = new();

    [Theory]
    [InlineData("en", true)]
    [InlineData("es", true)]
    [InlineData("fr", false)]
    [InlineData("EN", false)]
    [InlineData("", false)]
    public void Only_english_and_spanish_are_accepted(string locale, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new SetPreferredLocaleCommand(locale)).IsValid);
}
