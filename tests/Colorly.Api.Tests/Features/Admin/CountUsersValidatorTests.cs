using Colorly.Api.Features.Admin;

namespace Colorly.Api.Tests.Features.Admin;

public class CountUsersValidatorTests
{
    private static readonly CountUsersValidator Validator = new();

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("alice@example.com", true)]
    public void The_search_text_is_optional(string? text, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new CountUsersQuery(text)).IsValid);

    [Fact]
    public void The_search_text_is_at_most_100_characters_like_the_search() =>
        Assert.False(Validator.Validate(new CountUsersQuery(new string('a', 101))).IsValid);

    [Fact]
    public void The_text_of_the_search_is_kept_out_of_logs() =>
        Assert.Equal(nameof(CountUsersQuery), new CountUsersQuery("alice@example.com").ToString());
}
